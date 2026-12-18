using System.Runtime.InteropServices;
using Pulse.Core.Interfaces;
using Pulse.Core.Services;

namespace Pulse.Services.System;

/// <summary>
/// Surfaces real Windows Action Center / Toast notifications (WhatsApp, Discord, Chrome,
/// Windows system alerts) on the island without requiring MSIX package identity.
/// Reads isolated snapshot copies of %LOCALAPPDATA%\Microsoft\Windows\Notifications\wpndatabase.db.
/// </summary>
public sealed class WindowsToastNotificationService : IDisposable
{
    private const int SqliteOk = 0;
    private const int SqliteRow = 100;
    private const int SqliteOpenReadWrite = 0x00000002;
    private const int SqliteOpenReadOnly = 0x00000001;

    private readonly ISystemEventService _systemEvents;
    private readonly ISettingsService _settings;
    private readonly string _notificationsDir;
    private readonly string _dbPath;
    private readonly string _walPath;
    private readonly string _shmPath;
    private readonly object _debounceSync = new();
    private readonly SemaphoreSlim _scanGate = new(1, 1);
    private FileSystemWatcher? _watcher;
    private readonly Timer _pollTimer;

    private CancellationTokenSource? _debounceCts;
    private long _lastSeenOrder;
    private bool _seeded;
    private bool _started;
    private bool _enabled;
    private ulong _lastKnownSignature;
    private long _firstPendingScanTick;
    private volatile bool _throttled;
    private volatile bool _disposed;

    public WindowsToastNotificationService(ISystemEventService systemEvents, ISettingsService settings)
    {
        _systemEvents = systemEvents ?? throw new ArgumentNullException(nameof(systemEvents));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _enabled = _settings.Current.SystemToastNotifications;
        _settings.SettingsChanged += OnSettingsChanged;

        _notificationsDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Microsoft",
            "Windows",
            "Notifications");
        _dbPath = Path.Combine(_notificationsDir, "wpndatabase.db");
        _walPath = _dbPath + "-wal";
        _shmPath = _dbPath + "-shm";

        // Timer starts paused; Start() activates it after the island window has rendered.
        _pollTimer = new Timer(
            _ => CheckForMetadataChange(),
            null,
            Timeout.InfiniteTimeSpan,
            TimeSpan.FromMilliseconds(350));
    }

    /// <summary>
    /// Starts monitoring Windows Action Center notifications off the UI startup path.
    /// </summary>
    public void Start()
    {
        if (_disposed || _started)
        {
            return;
        }

        _started = true;
        _enabled = _settings.Current.SystemToastNotifications;

        if (Directory.Exists(_notificationsDir))
        {
            try
            {
                _watcher = new FileSystemWatcher(_notificationsDir, "wpndatabase.db*")
                {
                    IncludeSubdirectories = false,
                    NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName
                };
                _watcher.Changed += OnDatabaseFileChanged;
                _watcher.Created += OnDatabaseFileChanged;
                _watcher.EnableRaisingEvents = false;
            }
            catch (Exception ex)
            {
                CrashLogger.Write("WindowsToastNotificationService.WatcherInit", ex);
                _watcher?.Dispose();
                _watcher = null;
            }
        }

        if (_enabled)
        {
            _ = Task.Run(SeedBaselineOrderAsync);
        }
    }

    /// <summary>
    /// Slows fallback metadata polling while the island is hidden (e.g. fullscreen/game mode)
    /// and restores responsive 350ms polling with an immediate catch-up scan when visible again.
    /// </summary>
    public void SetThrottled(bool throttled)
    {
        if (_disposed || _throttled == throttled)
        {
            return;
        }

        _throttled = throttled;
        if (!_started || !_enabled || !_seeded)
        {
            return;
        }

        try
        {
            var intervalMs = throttled ? 2500 : 350;
            _pollTimer.Change(throttled ? intervalMs : 50, intervalMs);
        }
        catch (ObjectDisposedException)
        {
        }
    }

    private void OnSettingsChanged(object? sender, Core.Models.AppSettings settings)
    {
        if (_disposed || _enabled == settings.SystemToastNotifications)
        {
            return;
        }

        _enabled = settings.SystemToastNotifications;
        if (!_enabled)
        {
            CancelPendingScan();
            try
            {
                _pollTimer.Change(Timeout.Infinite, Timeout.Infinite);
                if (_watcher is not null)
                {
                    _watcher.EnableRaisingEvents = false;
                }
            }
            catch (ObjectDisposedException)
            {
            }
            return;
        }

        _seeded = false;
        if (!_started)
        {
            return;
        }

        _ = Task.Run(SeedBaselineOrderAsync);
    }

    private void OnDatabaseFileChanged(object sender, FileSystemEventArgs e)
    {
        if (_disposed || !_enabled)
        {
            return;
        }

        ScheduleScan();
    }

    private void CheckForMetadataChange()
    {
        if (_disposed || !_enabled || !File.Exists(_dbPath))
        {
            return;
        }

        try
        {
            var signature = ComputeDatabaseSignature();
            if (signature != _lastKnownSignature)
            {
                _lastKnownSignature = signature;
                ScheduleScan();
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Ignore transient file lock errors during poll check.
        }
        catch (Exception ex)
        {
            CrashLogger.Write("WindowsToastNotificationService.CheckForMetadataChange", ex);
        }
    }

    /// <summary>
    /// Probes the 48-byte SQLite WAL-index (-shm) header plus db/wal metadata.
    /// Windows NTFS often defers updating LastWriteTime/Length on open WAL handles,
    /// whereas the WAL-index iChange/mxFrame counters update immediately on every commit.
    /// </summary>
    private ulong ComputeDatabaseSignature()
    {
        const ulong offsetBasis = 14695981039346656037UL;
        const ulong prime = 1099511628211UL;
        ulong hash = offsetBasis;

        static ulong MixUInt64(ulong h, ulong value)
        {
            h ^= value;
            return h * prime;
        }

        if (File.Exists(_shmPath))
        {
            try
            {
                Span<byte> header = stackalloc byte[48];
                using var fs = new FileStream(_shmPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                var read = fs.Read(header);
                for (int i = 0; i < read; i++)
                {
                    hash = (hash ^ header[i]) * prime;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
            }
        }

        if (File.Exists(_walPath))
        {
            var walInfo = new FileInfo(_walPath);
            hash = MixUInt64(hash, (ulong)walInfo.Length);
            hash = MixUInt64(hash, (ulong)walInfo.LastWriteTimeUtc.Ticks);
        }

        var dbInfo = new FileInfo(_dbPath);
        hash = MixUInt64(hash, (ulong)dbInfo.Length);
        hash = MixUInt64(hash, (ulong)dbInfo.LastWriteTimeUtc.Ticks);
        return hash;
    }

    private void CancelPendingScan()
    {
        CancellationTokenSource? prev;
        lock (_debounceSync)
        {
            prev = _debounceCts;
            _debounceCts = null;
        }

        if (prev is not null)
        {
            try { prev.Cancel(); } catch (ObjectDisposedException) { }
        }
    }

    private void ScheduleScan()
    {
        CancellationTokenSource? prev;
        CancellationTokenSource nextCts;
        lock (_debounceSync)
        {
            if (_disposed || !_enabled)
            {
                return;
            }

            var nowTick = Environment.TickCount64;
            if (_debounceCts is not null)
            {
                // Cap debounce deferral at 150ms so continuous WPN DB writes cannot starve toast delivery.
                if (nowTick - _firstPendingScanTick >= 150)
                {
                    return;
                }
            }
            else
            {
                _firstPendingScanTick = nowTick;
            }

            prev = _debounceCts;
            nextCts = new CancellationTokenSource();
            _debounceCts = nextCts;
        }

        if (prev is not null)
        {
            try { prev.Cancel(); } catch (ObjectDisposedException) { }
        }

        _ = Task.Run(() => RunDebouncedScanAsync(nextCts));
    }

    private async Task RunDebouncedScanAsync(CancellationTokenSource cts)
    {
        try
        {
            await Task.Delay(50, cts.Token).ConfigureAwait(false);
            await ScanNewToastsAsync(cts.Token).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException)
        {
        }
        catch (Exception ex)
        {
            CrashLogger.Write("WindowsToastNotificationService.ScheduleScan", ex);
        }
        finally
        {
            lock (_debounceSync)
            {
                if (ReferenceEquals(_debounceCts, cts))
                {
                    _debounceCts = null;
                }
            }

            cts.Dispose();
        }
    }

    private async Task SeedBaselineOrderAsync()
    {
        var gateEntered = false;
        try
        {
            await _scanGate.WaitAsync().ConfigureAwait(false);
            gateEntered = true;
            if (_disposed || !File.Exists(_dbPath))
            {
                _seeded = true;
                return;
            }

            UpdateMetadataBaseline();
            if (TryQueryMaxOrder(out var maxOrder))
            {
                _lastSeenOrder = Math.Max(_lastSeenOrder, maxOrder);
            }

            _seeded = true;
            if (!_disposed && _enabled && _started)
            {
                try
                {
                    if (_watcher is not null)
                    {
                        _watcher.EnableRaisingEvents = true;
                    }

                    var intervalMs = _throttled ? 2500 : 350;
                    _pollTimer.Change(intervalMs, intervalMs);
                }
                catch (ObjectDisposedException)
                {
                }
            }
        }
        catch (ObjectDisposedException)
        {
        }
        catch (Exception ex)
        {
            CrashLogger.Write("WindowsToastNotificationService.SeedBaseline", ex);
            _seeded = true;
        }
        finally
        {
            if (gateEntered)
            {
                try { _scanGate.Release(); } catch (ObjectDisposedException) { }
            }
        }
    }

    private void UpdateMetadataBaseline()
    {
        try
        {
            _lastKnownSignature = ComputeDatabaseSignature();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    private async Task ScanNewToastsAsync(CancellationToken cancellationToken)
    {
        if (_disposed || cancellationToken.IsCancellationRequested || !File.Exists(_dbPath))
        {
            return;
        }

        var gateEntered = false;
        try
        {
            await _scanGate.WaitAsync(cancellationToken).ConfigureAwait(false);
            gateEntered = true;
            if (_disposed || cancellationToken.IsCancellationRequested)
            {
                return;
            }

            if (!_seeded)
            {
                UpdateMetadataBaseline();
                if (TryQueryMaxOrder(out var maxOrder))
                {
                    _lastSeenOrder = Math.Max(_lastSeenOrder, maxOrder);
                }

                _seeded = true;
                return;
            }

            if (!_enabled || !_settings.Current.SystemToastNotifications)
            {
                UpdateMetadataBaseline();
                if (TryQueryMaxOrder(out var skippedMax))
                {
                    _lastSeenOrder = Math.Max(_lastSeenOrder, skippedMax);
                }

                return;
            }

            var toasts = ReadToastsAfterOrder(_lastSeenOrder, out var readSucceeded);
            foreach (var (order, primaryId, payload) in toasts)
            {
                if (order > _lastSeenOrder)
                {
                    _lastSeenOrder = order;
                }

                var parsed = ToastNotificationParser.TryParse(primaryId, payload);
                if (parsed is null)
                {
                    continue;
                }

                _systemEvents.ReportSystemToast(
                    order.ToString(),
                    parsed.Title,
                    parsed.Subtitle,
                    parsed.IconGlyph,
                    parsed.IsHighPriority);
            }

            // Only advance metadata signature when SQLite snapshot read succeeded and no batch overflow remains;
            // transient lock failures keep signature stale so the next poll tick retries automatically.
            if (readSucceeded && toasts.Count < 50)
            {
                UpdateMetadataBaseline();
            }
            else if (readSucceeded && toasts.Count >= 50)
            {
                ScheduleScan();
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException)
        {
        }
        catch (Exception ex)
        {
            CrashLogger.Write("WindowsToastNotificationService.ScanNewToasts", ex);
        }
        finally
        {
            if (gateEntered)
            {
                try { _scanGate.Release(); } catch (ObjectDisposedException) { }
            }
        }
    }

    private bool TryQueryMaxOrder(out long maxOrder)
    {
        maxOrder = 0;
        var tempDir = CreateSnapshotDirectory();
        if (tempDir is null)
        {
            return false;
        }

        IntPtr db = IntPtr.Zero;
        IntPtr stmt = IntPtr.Zero;
        try
        {
            var snapDb = Path.Combine(tempDir, "wpndatabase.db");
            var flags = File.Exists(snapDb + "-wal") ? SqliteOpenReadWrite : SqliteOpenReadOnly;
            if (sqlite3_open_v2(snapDb, out db, flags, IntPtr.Zero) != SqliteOk)
            {
                return false;
            }

            const string sql = "SELECT COALESCE(MAX([Order]), 0) FROM Notification;";
            if (sqlite3_prepare_v2(db, sql, -1, out stmt, out _) != SqliteOk)
            {
                return false;
            }

            if (sqlite3_step(stmt) == SqliteRow)
            {
                maxOrder = sqlite3_column_int64(stmt, 0);
            }

            return true;
        }
        finally
        {
            if (stmt != IntPtr.Zero) _ = sqlite3_finalize(stmt);
            if (db != IntPtr.Zero) _ = sqlite3_close_v2(db);
            TryDeleteDirectory(tempDir);
        }
    }

    private List<(long Order, string PrimaryId, byte[] Payload)> ReadToastsAfterOrder(long minOrder, out bool readSucceeded)
    {
        readSucceeded = false;
        var results = new List<(long Order, string PrimaryId, byte[] Payload)>();
        var tempDir = CreateSnapshotDirectory();
        if (tempDir is null)
        {
            return results;
        }

        IntPtr db = IntPtr.Zero;
        IntPtr stmt = IntPtr.Zero;
        try
        {
            var snapDb = Path.Combine(tempDir, "wpndatabase.db");
            var flags = File.Exists(snapDb + "-wal") ? SqliteOpenReadWrite : SqliteOpenReadOnly;
            if (sqlite3_open_v2(snapDb, out db, flags, IntPtr.Zero) != SqliteOk)
            {
                return results;
            }

            const string sql = """
                SELECT n.[Order], COALESCE(h.PrimaryId, ''), n.Payload
                FROM Notification n
                LEFT JOIN NotificationHandler h ON n.HandlerId = h.RecordId
                WHERE n.[Order] > ?1 AND n.Type = 'toast' AND n.Payload IS NOT NULL
                ORDER BY n.[Order] ASC
                LIMIT 50;
                """;

            if (sqlite3_prepare_v2(db, sql, -1, out stmt, out _) != SqliteOk)
            {
                return results;
            }

            _ = sqlite3_bind_int64(stmt, 1, minOrder);

            while (sqlite3_step(stmt) == SqliteRow)
            {
                var order = sqlite3_column_int64(stmt, 0);
                var primaryIdPtr = sqlite3_column_text(stmt, 1);
                var primaryId = primaryIdPtr != IntPtr.Zero ? (Marshal.PtrToStringUTF8(primaryIdPtr) ?? string.Empty) : string.Empty;

                var blobPtr = sqlite3_column_blob(stmt, 2);
                var blobLength = sqlite3_column_bytes(stmt, 2);
                if (blobPtr == IntPtr.Zero || blobLength <= 0)
                {
                    continue;
                }

                var payload = new byte[blobLength];
                Marshal.Copy(blobPtr, payload, 0, blobLength);
                results.Add((order, primaryId, payload));
            }

            readSucceeded = true;
        }
        finally
        {
            if (stmt != IntPtr.Zero) _ = sqlite3_finalize(stmt);
            if (db != IntPtr.Zero) _ = sqlite3_close_v2(db);
            TryDeleteDirectory(tempDir);
        }

        return results;
    }

    private string? CreateSnapshotDirectory()
    {
        if (!File.Exists(_dbPath))
        {
            return null;
        }

        var dir = Path.Combine(Path.GetTempPath(), "PulseToastSnap_" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(dir);
            CopyShared(_dbPath, Path.Combine(dir, "wpndatabase.db"));
            if (File.Exists(_walPath))
            {
                CopyShared(_walPath, Path.Combine(dir, "wpndatabase.db-wal"));
            }

            // Intentionally do NOT copy wpndatabase.db-shm: omitting -shm forces SQLite to
            // rebuild the WAL index from every committed frame in wpndatabase.db-wal cleanly.
            return dir;
        }
        catch
        {
            TryDeleteDirectory(dir);
            return null;
        }
    }

    private static void CopyShared(string source, string destination)
    {
        using var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var output = new FileStream(destination, FileMode.Create, FileAccess.Write, FileShare.None);
        input.CopyTo(output);
    }

    private static void TryDeleteDirectory(string dir)
    {
        try
        {
            if (Directory.Exists(dir))
            {
                Directory.Delete(dir, recursive: true);
            }
        }
        catch
        {
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _settings.SettingsChanged -= OnSettingsChanged;
        try { _pollTimer.Dispose(); } catch (ObjectDisposedException) { }

        if (_watcher is not null)
        {
            _watcher.EnableRaisingEvents = false;
            _watcher.Changed -= OnDatabaseFileChanged;
            _watcher.Created -= OnDatabaseFileChanged;
            _watcher.Dispose();
        }

        CancelPendingScan();
        try
        {
            if (_scanGate.Wait(200))
            {
                _scanGate.Dispose();
            }
        }
        catch (ObjectDisposedException)
        {
        }
    }

    // ---- winsqlite3.dll UTF-8 P/Invoke ----

    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int sqlite3_open_v2(
        [MarshalAs(UnmanagedType.LPUTF8Str)] string filename,
        out IntPtr ppDb,
        int flags,
        IntPtr zVfs);

    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int sqlite3_close_v2(IntPtr db);

    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int sqlite3_prepare_v2(
        IntPtr db,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string zSql,
        int nByte,
        out IntPtr ppStmt,
        out IntPtr pzTail);

    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int sqlite3_bind_int64(IntPtr pStmt, int index, long value);

    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int sqlite3_step(IntPtr pStmt);

    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern long sqlite3_column_int64(IntPtr pStmt, int iCol);

    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr sqlite3_column_text(IntPtr pStmt, int iCol);

    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr sqlite3_column_blob(IntPtr pStmt, int iCol);

    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int sqlite3_column_bytes(IntPtr pStmt, int iCol);

    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int sqlite3_finalize(IntPtr pStmt);
}

