using System.Data;
using System.Globalization;
using System.Reflection;
using Microsoft.Data.Sqlite;

namespace UsbGuard.Core;

public sealed record DemoLease(Guid Id, string SharePath, string ConfigPath, IReadOnlyList<DemoFixtureId> Fixtures);
public sealed record DemoReportFile(DemoResult Result, string SandboxStatus);
public sealed record DemoReport(Guid RunId, string TimeUtc, string? AppVersion, long AuditEvents,
    IReadOnlyList<DemoReportFile> Files, DemoOrigin? Origin);

public sealed class DemoRepository : IDisposable
{
    const int MaxOutputBytes = 128 * 1024;
    static readonly string? AppVersion = typeof(DemoRepository).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
    static readonly TimeSpan SandboxStartupGrace = TimeSpan.FromSeconds(30);
    readonly string staging;
    readonly string published;
    readonly string shares;
    readonly string legacyShares;
    readonly string databasePath;
    readonly string connectionString;
    readonly FileStream writerLock;

    public DemoRepository(string demoRoot, string databasePath, string? sandboxShareRoot = null)
    {
        Directory.CreateDirectory(demoRoot);
        writerLock = new FileStream(Path.Combine(demoRoot, "demo.lock"), FileMode.OpenOrCreate,
            FileAccess.ReadWrite, FileShare.None);
        try
        {
            staging = Directory.CreateDirectory(Path.Combine(demoRoot, "staging")).FullName;
            published = Directory.CreateDirectory(Path.Combine(demoRoot, "published")).FullName;
            legacyShares = Path.GetFullPath(Path.Combine(demoRoot, "views"));
            shares = Directory.CreateDirectory(sandboxShareRoot ?? legacyShares).FullName;
            if (File.GetAttributes(shares).HasFlag(FileAttributes.ReparsePoint))
                throw new InvalidDataException("Thư mục xem Sandbox đã bị chuyển hướng.");
            this.databasePath = Path.GetFullPath(databasePath);
            connectionString = new SqliteConnectionStringBuilder { DataSource = this.databasePath, Pooling = false }.ToString();
            using var db = Open();
            using var cmd = Command(db, """
                CREATE TABLE IF NOT EXISTS demo_run (id TEXT PRIMARY KEY, time TEXT NOT NULL, app_version TEXT);
                CREATE TABLE IF NOT EXISTS demo_result (run_id TEXT NOT NULL, fixture INTEGER NOT NULL,
                    input_hash TEXT, output_hash TEXT, reason TEXT NOT NULL, PRIMARY KEY (run_id, fixture));
                CREATE TABLE IF NOT EXISTS demo_view (id TEXT PRIMARY KEY, run_id TEXT NOT NULL,
                    time TEXT NOT NULL, file_count INTEGER NOT NULL, status TEXT NOT NULL, requested TEXT);
                """);
            cmd.ExecuteNonQuery();
            EnsureHistoryColumns(db);
            DemoAudit.Initialize(db);
            ReconcileDirectories(db);
        }
        catch
        {
            writerLock.Dispose();
            throw;
        }
    }

    SqliteConnection Open()
    {
        var db = new SqliteConnection(connectionString);
        db.Open();
        return db;
    }

    static SqliteCommand Command(SqliteConnection db, string sql, params (string Name, object? Value)[] parameters)
    {
        var cmd = db.CreateCommand();
        cmd.CommandText = sql;
        foreach (var (name, value) in parameters) cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        return cmd;
    }

    static void EnsureHistoryColumns(SqliteConnection db)
    {
        using var txn = db.BeginTransaction(deferred: false);
        foreach (var (table, name) in new[]
        {
            ("demo_run", "app_version"), ("demo_run", "source"), ("demo_run", "attachment"),
            ("demo_run", "device_decision"), ("demo_result", "input_name")
        })
        {
            using var check = Command(db, "SELECT 1 FROM pragma_table_info($table) WHERE name=$name", ("$table", table), ("$name", name));
            check.Transaction = txn;
            if (check.ExecuteScalar() is not null) continue;
            using var migrate = Command(db, $"ALTER TABLE {table} ADD COLUMN {name} TEXT");
            migrate.Transaction = txn;
            migrate.ExecuteNonQuery();
        }
        txn.Commit();
    }

    static string DirectoryFor(string parent, Guid id) => Path.Combine(parent, id.ToString("N"));

    internal string CreateStaging(Guid id) => Directory.CreateDirectory(DirectoryFor(staging, id)).FullName;

    internal void DiscardStaging(Guid id) => DeleteDirectory(DirectoryFor(staging, id));

    internal ServiceImportResult ExportApprovedServiceRun(DemoRun run)
    {
        var stored = Reload(run.Id);
        var outputs = stored.Results.Where(result => result.CanOpen).ToDictionary(result => result.FixtureId,
            result => ReadVerified(Path.Combine(DirectoryFor(published, stored.Id), DemoFixtures.Get(result.FixtureId).Name),
                result.FixtureId, result.OutputHash!));
        return new(stored, outputs);
    }

    internal void AcceptApprovedServiceRun(ServiceImportResult response, CancellationToken cancel)
    {
        DemoRun run = response.Run;
        if (run.Id == Guid.Empty || run.Origin is not { Simulated: false, AttachmentId: Guid attachment } || attachment == Guid.Empty)
            throw new InvalidDataException("Invalid service import origin.");
        var approved = run.Results.Where(result => result.CanOpen).ToArray();
        if (approved.Length != response.Outputs.Count || approved.Select(item => item.FixtureId).Distinct().Count() != approved.Length)
            throw new InvalidDataException("Service output list does not match the approved results.");
        string stagingPath = CreateStaging(run.Id);
        try
        {
            foreach (var item in approved)
            {
                cancel.ThrowIfCancellationRequested();
                var fixture = DemoFixtures.Get(item.FixtureId);
                if (item.InputHash != fixture.InputHash || !response.Outputs.TryGetValue(item.FixtureId, out var bytes))
                    throw new InvalidDataException("Unexpected service output.");
                string path = Path.Combine(stagingPath, fixture.Name);
                File.WriteAllBytes(path, bytes);
                ReadVerified(path, item.FixtureId, item.OutputHash!);
            }
            Commit(run, cancel.ThrowIfCancellationRequested);
        }
        finally { DiscardStaging(run.Id); }
    }

    internal byte[] ReadVerified(string path, DemoFixtureId fixtureId, string expectedHash)
    {
        var fixture = DemoFixtures.Get(fixtureId);
        if (!fixture.CanSanitize || (!fixture.UsesRecordedHash && fixture.OutputHash != expectedHash))
            throw new InvalidDataException("SHA-256 lưu trong phiên không khớp đầu ra mẫu.");
        if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
            throw new InvalidDataException("Tệp kết quả đã bị chuyển hướng.");
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        int limit = fixture.Id switch
        {
            DemoFixtureId.RasterPdf => DemoFixtureManifest.PdfOutputLimit,
            _ when fixture.IsOffice => DemoOfficePackage.MaxBytes,
            _ => MaxOutputBytes
        };
        if (file.Length <= 0 || file.Length > limit) throw new InvalidDataException("Kích thước tệp kết quả không hợp lệ.");
        byte[] bytes = new byte[checked((int)file.Length)];
        file.ReadExactly(bytes);
        if (fixture.IsPdf && !DemoFixtures.IsPdf(bytes)) throw new InvalidDataException("Đầu ra raster không có chữ ký PDF.");
        if (fixture.IsOffice && !DemoFixtures.IsZip(bytes)) throw new InvalidDataException("Đầu ra không có chữ ký gói Office.");
        if (DemoFixtureManifest.Hash(bytes) != expectedHash)
            throw new InvalidDataException("Mã SHA-256 của đầu ra đã thay đổi.");
        return bytes;
    }

    internal void Commit(DemoRun run, Action ensureAttachment)
    {
        ensureAttachment();
        string export = DirectoryFor(published, run.Id);
        Directory.Move(DirectoryFor(staging, run.Id), export);
        // An interruption before commit leaves an orphan directory for startup reconciliation.
        try { WriteRun(run, ensureAttachment); }
        catch (OperationCanceledException)
        {
            DeleteDirectory(export);
            throw;
        }
    }

    void WriteRun(DemoRun run, Action ensureAttachment)
    {
        using var db = Open();
        using var txn = db.BeginTransaction(deferred: false);
        string id = run.Id.ToString("N");
        string time = DemoAudit.UtcNow();
        string? source = run.Origin?.Simulated switch { true => "simulation", false => "windows", _ => null };
        string? attachment = run.Origin?.AttachmentId?.ToString("N");
        string? deviceDecision = run.Origin?.DeviceDecision?.ToString();
        using var session = Command(db, """
            INSERT INTO demo_run(id,time,app_version,source,attachment,device_decision)
            VALUES ($id,$time,$version,$source,$attachment,$decision)
            """, ("$id", id), ("$time", time), ("$version", AppVersion), ("$source", source),
            ("$attachment", attachment), ("$decision", deviceDecision));
        session.Transaction = txn;
        session.ExecuteNonQuery();
        DemoAudit.RecordRun(db, txn, id, time, AppVersion, source, attachment, deviceDecision);
        int rejected = 0;
        foreach (var item in run.Results)
        {
            int key = item.FixtureId == DemoResult.Unrecognized ? --rejected : (int)item.FixtureId;
            using var result = Command(db, """
                INSERT INTO demo_result(run_id,fixture,input_hash,output_hash,reason,input_name)
                VALUES ($id,$fixture,$input,$output,$reason,$name)
                """, ("$id", id), ("$fixture", key), ("$input", item.InputHash),
                ("$output", item.OutputHash), ("$reason", item.Reason), ("$name", item.InputName));
            result.Transaction = txn;
            result.ExecuteNonQuery();
            DemoAudit.RecordDecision(db, txn, id, key, item);
        }
        ensureAttachment();
        txn.Commit();
    }

    public DemoRun? Latest()
    {
        using var db = Open();
        using var cmd = Command(db, "SELECT id FROM demo_run ORDER BY time DESC, rowid DESC LIMIT 1");
        return cmd.ExecuteScalar() is string id ? ReadRun(db, Guid.ParseExact(id, "N")) : null;
    }

    public DemoRun Reload(Guid id)
    {
        using var db = Open();
        return ReadRun(db, id);
    }

    DemoRun ReadRun(SqliteConnection db, Guid id)
    {
        using var txn = db.BeginTransaction(deferred: true);
        return ReadRun(db, txn, id);
    }

    DemoRun ReadRun(SqliteConnection db, SqliteTransaction txn, Guid id, bool auditVerified = false)
    {
        using var cmd = Command(db, "SELECT fixture,input_hash,output_hash,reason,input_name FROM demo_result WHERE run_id=$id ORDER BY fixture",
            ("$id", id.ToString("N")));
        cmd.Transaction = txn;
        var results = new List<DemoResult>();
        using (var rows = cmd.ExecuteReader())
        {
            while (rows.Read())
                results.Add(new DemoResult(ReadFixture(rows.GetInt32(0)), rows.GetValue(1) as string,
                    rows.GetValue(2) as string, rows.GetString(3), rows.GetValue(4) as string));
        }
        bool documentsAudited = auditVerified ||
            (results.Any(item => item.CanOpen && DemoFixtures.Get(item.FixtureId).UsesRecordedHash) &&
                DemoAudit.VerifySnapshot(db, txn).Valid);
        for (int i = 0; i < results.Count; i++)
        {
            var result = results[i];
            if (!result.CanOpen || result.OutputHash is not string hash) continue;
            var fixture = DemoFixtures.Get(result.FixtureId);
            try
            {
                if (fixture.UsesRecordedHash && (!documentsAudited || fixture.InputHash != result.InputHash))
                    throw new InvalidDataException("Tài liệu không khớp nhật ký đã ghi.");
                ReadVerified(Path.Combine(DirectoryFor(published, id), result.Name), result.FixtureId, hash);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                string reason = fixture.UsesRecordedHash ? "Đầu ra tài liệu không nguyên vẹn hoặc không khớp nhật ký." :
                    "Không tìm thấy đầu ra nguyên vẹn.";
                results[i] = result with { OutputHash = null, Reason = reason };
            }
        }
        using var session = Command(db, "SELECT source,attachment,device_decision FROM demo_run WHERE id=$id",
            ("$id", id.ToString("N")));
        session.Transaction = txn;
        using var data = session.ExecuteReader();
        DemoOrigin? origin = data.Read() ? ReadOrigin(data, 0) : null;
        return new DemoRun(id, results, origin);
    }

    public DemoLease PrepareView(DemoRun expected)
    {
        using var db = Open();
        using var txn = db.BeginTransaction(deferred: false);
        if (ActiveLeaseId(db, txn) is not null)
            throw new InvalidOperationException("Đóng phiên Windows Sandbox trước khi mở nhóm khác.");
        if (!DemoAudit.VerifySnapshot(db, txn).Valid)
            throw new InvalidDataException("Nhật ký không khớp, không thể chia sẻ tệp với Windows Sandbox.");
        var displayed = expected.Results.Where(item => item.CanOpen)
            .Select(item => (item.FixtureId, item.OutputHash)).ToHashSet();
        var eligible = ReadRun(db, txn, expected.Id, auditVerified: true).Results.Where(item => item.CanOpen).ToArray();
        if (eligible.Length == 0 || !displayed.SetEquals(eligible.Select(item => (item.FixtureId, item.OutputHash))))
            throw new InvalidDataException("Nhóm tệp đủ điều kiện đã thay đổi. Tải lại kết quả.");

        var id = Guid.NewGuid();
        string leaseRoot = DirectoryFor(shares, id);
        string share = Path.Combine(leaseRoot, "files");
        Directory.CreateDirectory(share);
        try
        {
            foreach (var item in eligible)
            {
                byte[] bytes = ReadVerified(Path.Combine(DirectoryFor(published, expected.Id), item.Name),
                    item.FixtureId, item.OutputHash!);
                string target = Path.Combine(share, item.Name);
                using (var file = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    file.Write(bytes);
                ReadVerified(target, item.FixtureId, item.OutputHash!);
            }
            if (Directory.EnumerateFileSystemEntries(share).Count() != eligible.Length)
                throw new InvalidDataException("Thư mục chia sẻ không khớp nhóm tệp đã chọn.");
            using var cmd = Command(db, """
                INSERT INTO demo_view(id,run_id,time,file_count,status) VALUES ($id,$run,$time,$count,'Prepared')
                """,
                ("$id", id.ToString("N")), ("$run", expected.Id.ToString("N")),
                ("$time", DemoAudit.UtcNow()), ("$count", eligible.Length));
            cmd.Transaction = txn;
            cmd.ExecuteNonQuery();
            DemoAudit.RecordView(db, txn, id.ToString("N"), "prepared");
            txn.Commit();
            return new DemoLease(id, share, Path.Combine(leaseRoot, "view.wsb"), eligible.Select(item => item.FixtureId).ToArray());
        }
        catch
        {
            DeleteDirectory(leaseRoot);
            throw;
        }
    }

    public Guid? ActiveLeaseId()
    {
        using var db = Open();
        return ActiveLeaseId(db);
    }

    static Guid? ActiveLeaseId(SqliteConnection db, SqliteTransaction? txn = null)
    {
        using var cmd = Command(db, "SELECT id FROM demo_view WHERE status IN ('Prepared','LaunchRequested') LIMIT 1");
        cmd.Transaction = txn;
        return cmd.ExecuteScalar() is string id ? Guid.ParseExact(id, "N") : null;
    }

    public void RecordLaunchRequested(Guid id) => RecordLeaseTransition(id, "LaunchRequested", "launch-requested", remove: false);

    public void RecordLaunchFailed(Guid id) => RecordLeaseTransition(id, "Failed", "launch-failed", remove: true);

    internal bool TryConfirmViewClosed(Guid id, SandboxSessionState state, DateTimeOffset now)
    {
        if (state != SandboxSessionState.NoRunning) return false;
        using var db = Open();
        using var txn = db.BeginTransaction(deferred: false);
        using var cmd = Command(db, """
            SELECT COALESCE(requested,time) FROM demo_view
            WHERE id=$id AND status IN ('Prepared','LaunchRequested')
            """, ("$id", id.ToString("N")));
        cmd.Transaction = txn;
        if (cmd.ExecuteScalar() is not string timestamp ||
            !DateTimeOffset.TryParseExact(timestamp, "O", CultureInfo.InvariantCulture, DateTimeStyles.None, out var started) ||
            now - started < SandboxStartupGrace)
            return false;
        bool changed = ChangeLease(db, txn, id, "Closed", "closed");
        txn.Commit();
        if (changed) RemoveViewDirectories(id);
        return changed;
    }

    void RecordLeaseTransition(Guid id, string status, string operation, bool remove)
    {
        using var db = Open();
        using var txn = db.BeginTransaction(deferred: false);
        bool changed = ChangeLease(db, txn, id, status, operation);
        txn.Commit();
        if (changed && remove) RemoveViewDirectories(id);
    }

    static bool ChangeLease(SqliteConnection db, SqliteTransaction txn, Guid id, string status, string operation)
    {
        string key = id.ToString("N");
        using var cmd = Command(db, """
            UPDATE demo_view SET status=$status,
                requested=CASE WHEN $status='LaunchRequested' THEN $now ELSE requested END
            WHERE id=$id AND (status='Prepared' OR ($status='Closed' AND status='LaunchRequested'))
            """, ("$status", status), ("$id", key), ("$now", DemoAudit.UtcNow()));
        cmd.Transaction = txn;
        if (cmd.ExecuteNonQuery() == 0) return false;
        DemoAudit.RecordView(db, txn, key, operation);
        return true;
    }

    void RemoveViewDirectories(Guid id)
    {
        DeleteDirectory(DirectoryFor(shares, id));
        if (HasLegacyShareRoot()) DeleteDirectory(DirectoryFor(legacyShares, id));
    }

    internal DemoAuditCheck VerifyAudit() => DemoAudit.Verify(databasePath);

    const string HistorySelect = """
            SELECT r.time AS 'Giờ UTC', r.id AS 'Phiên', d.fixture AS 'Mẫu', d.reason AS 'Kết quả',
                   d.input_hash AS 'SHA-256 đầu vào', d.output_hash AS 'SHA-256 đầu ra',
                   CASE WHEN d.output_hash IS NULL THEN '' ELSE COALESCE((SELECT CASE
                        WHEN v.status='Closed' AND v.requested IS NOT NULL THEN 'Đã yêu cầu mở · Đã xác nhận đóng'
                        WHEN v.status='Closed' THEN 'Đã xác nhận đóng'
                        WHEN v.status='Failed' THEN 'Yêu cầu mở thất bại'
                        WHEN v.requested IS NOT NULL THEN 'Đã yêu cầu mở'
                        ELSE 'Đang chờ xác nhận' END
                     FROM demo_view v WHERE v.run_id=r.id ORDER BY v.time DESC, v.rowid DESC LIMIT 1), '') END AS 'Windows Sandbox',
                   r.app_version, r.source, r.attachment, r.device_decision, d.input_name
            FROM demo_run r JOIN demo_result d ON d.run_id=r.id
            """;

    public DemoReport ReadReport(Guid id)
    {
        using var db = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = databasePath, Mode = SqliteOpenMode.ReadOnly, Pooling = false
        }.ToString());
        db.Open();
        using var txn = db.BeginTransaction(deferred: true);
        var audit = DemoAudit.VerifySnapshot(db, txn);
        if (!audit.Valid) throw new InvalidDataException("Nhật ký không khớp, không thể xuất báo cáo đã xác minh.");

        using var cmd = Command(db, HistorySelect + "\nWHERE r.id=$id ORDER BY d.fixture", ("$id", id.ToString("N")));
        cmd.Transaction = txn;
        using var rows = cmd.ExecuteReader();
        if (!rows.Read()) throw new InvalidDataException("Không tìm thấy phiên đã chọn.");
        string time = rows.GetString(0);
        string? version = rows.IsDBNull(7) ? null : rows.GetString(7);
        var origin = ReadOrigin(rows, 8);
        var files = new List<DemoReportFile>();
        do
        {
            var item = new DemoResult(ReadFixture(rows.GetInt32(2)), rows.GetValue(4) as string,
                rows.GetValue(5) as string, rows.GetString(3), rows.GetValue(11) as string);
            files.Add(new DemoReportFile(item, rows.GetString(6)));
        }
        while (rows.Read());
        return new DemoReport(id, time, version, audit.Events, files, origin);
    }

    public DataTable GetHistory()
    {
        using var db = Open();
        using var cmd = Command(db, HistorySelect + "\nORDER BY r.time DESC,d.fixture LIMIT 1000");
        using var rows = cmd.ExecuteReader();
        var table = new DataTable();
        foreach (string name in new[] { "Giờ UTC", "Nguồn", "Phiên", "Tệp", "Kết quả",
            "SHA-256 đầu vào", "SHA-256 đầu ra", "Windows Sandbox", "Phiên gắn USB", "Quyết định thiết bị" })
            table.Columns.Add(name, typeof(string));
        while (rows.Read())
        {
            var fixture = ReadFixture(rows.GetInt32(2));
            string name = rows.GetValue(11) as string ??
                (fixture == DemoResult.Unrecognized ? "Tệp ngoài bộ mẫu" : DemoFixtures.Get(fixture).Name);
            table.Rows.Add(rows.GetString(0), ReadOrigin(rows, 8)?.Label ?? "Lịch sử cũ", rows.GetString(1), name, rows.GetString(3),
                rows.GetValue(4), rows.GetValue(5), rows.GetString(6), rows.GetValue(9), rows.GetValue(10));
        }
        return table;
    }

    static DemoFixtureId ReadFixture(int key) => key < 0 ? DemoResult.Unrecognized : (DemoFixtureId)key;

    static DemoOrigin? ReadOrigin(SqliteDataReader rows, int column)
    {
        string? source = rows.GetValue(column) as string;
        if (source is not ("simulation" or "windows")) return null;
        var attachment = Guid.TryParseExact(rows.GetValue(column + 1) as string, "N", out var id) ? id : (Guid?)null;
        var decision = Enum.TryParse<DecisionReason>(rows.GetValue(column + 2) as string, out var reason)
            ? reason : (DecisionReason?)null;
        return new DemoOrigin(source == "simulation", attachment, decision);
    }

    void ReconcileDirectories(SqliteConnection db)
    {
        foreach (string directory in Directory.EnumerateDirectories(staging))
            if (Guid.TryParseExact(Path.GetFileName(directory), "N", out _)) DeleteDirectory(directory);
        Reconcile(db, published, "SELECT id FROM demo_run");
        const string activeViews = "SELECT id FROM demo_view WHERE status IN ('Prepared','LaunchRequested')";
        Reconcile(db, shares, activeViews);
        if (HasLegacyShareRoot()) Reconcile(db, legacyShares, activeViews);
    }

    bool HasLegacyShareRoot() =>
        !string.Equals(shares, legacyShares, StringComparison.OrdinalIgnoreCase) &&
        Directory.Exists(legacyShares) &&
        !File.GetAttributes(legacyShares).HasFlag(FileAttributes.ReparsePoint);

    static void Reconcile(SqliteConnection db, string root, string query)
    {
        var retained = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using var cmd = Command(db, query);
        using var rows = cmd.ExecuteReader();
        while (rows.Read()) retained.Add(rows.GetString(0));
        foreach (string directory in Directory.EnumerateDirectories(root))
        {
            string name = Path.GetFileName(directory);
            if (Guid.TryParseExact(name, "N", out _) && !retained.Contains(name)) DeleteDirectory(directory);
        }
    }

    static void DeleteDirectory(string directory)
    {
        try
        {
            if (Directory.Exists(directory) && !File.GetAttributes(directory).HasFlag(FileAttributes.ReparsePoint))
                Directory.Delete(directory, recursive: true);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    public void Dispose() => writerLock.Dispose();
}
