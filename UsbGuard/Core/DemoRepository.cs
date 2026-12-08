using System.Data;
using System.Globalization;
using Microsoft.Data.Sqlite;

namespace UsbGuard.Core;

public sealed record DemoLease(Guid Id, string SharePath, string ConfigPath, IReadOnlyList<DemoFixtureId> Fixtures);

public sealed class DemoRepository : IDisposable
{
    const int MaxOutputBytes = 128 * 1024;
    static readonly TimeSpan SandboxStartupGrace = TimeSpan.FromSeconds(30);
    readonly string staging;
    readonly string published;
    readonly string shares;
    readonly string legacyShares;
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
            connectionString = new SqliteConnectionStringBuilder { DataSource = databasePath, Pooling = false }.ToString();
            using var db = Open();
            using var cmd = Command(db, """
                CREATE TABLE IF NOT EXISTS demo_run (id TEXT PRIMARY KEY, time TEXT NOT NULL);
                CREATE TABLE IF NOT EXISTS demo_result (run_id TEXT NOT NULL, fixture INTEGER NOT NULL,
                    input_hash TEXT, output_hash TEXT, reason TEXT NOT NULL, PRIMARY KEY (run_id, fixture));
                CREATE TABLE IF NOT EXISTS demo_view (id TEXT PRIMARY KEY, run_id TEXT NOT NULL,
                    time TEXT NOT NULL, file_count INTEGER NOT NULL, status TEXT NOT NULL, requested TEXT);
                """);
            cmd.ExecuteNonQuery();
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

    static string DirectoryFor(string parent, Guid id) => Path.Combine(parent, id.ToString("N"));

    static string Now() => DateTimeOffset.UtcNow.ToString("O");

    internal string CreateStaging(Guid id) => Directory.CreateDirectory(DirectoryFor(staging, id)).FullName;

    internal void DiscardStaging(Guid id) => DeleteDirectory(DirectoryFor(staging, id));

    internal byte[] ReadVerified(string path, DemoFixtureId fixtureId, string expectedHash)
    {
        if (DemoFixtures.Get(fixtureId).OutputHash != expectedHash)
            throw new InvalidDataException("SHA-256 lưu trong phiên không khớp đầu ra mẫu.");
        if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
            throw new InvalidDataException("Tệp kết quả đã bị chuyển hướng.");
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (file.Length is <= 0 or > MaxOutputBytes) throw new InvalidDataException("Kích thước PNG kết quả không hợp lệ.");
        byte[] bytes = new byte[checked((int)file.Length)];
        file.ReadExactly(bytes);
        if (DemoFixtureManifest.Hash(bytes) != expectedHash)
            throw new InvalidDataException("Mã SHA-256 của đầu ra đã thay đổi.");
        return bytes;
    }

    internal void Commit(DemoRun run)
    {
        string export = DirectoryFor(published, run.Id);
        Directory.Move(DirectoryFor(staging, run.Id), export);
        // An interruption before commit leaves an orphan directory for startup reconciliation.
        using var db = Open();
        using var txn = db.BeginTransaction();
        using var session = Command(db, "INSERT INTO demo_run VALUES ($id,$time)",
            ("$id", run.Id.ToString("N")), ("$time", Now()));
        session.Transaction = txn;
        session.ExecuteNonQuery();
        foreach (var item in run.Results)
        {
            using var result = Command(db, "INSERT INTO demo_result VALUES ($id,$fixture,$input,$output,$reason)",
                ("$id", run.Id.ToString("N")), ("$fixture", (int)item.FixtureId), ("$input", item.InputHash),
                ("$output", item.OutputHash), ("$reason", item.Reason));
            result.Transaction = txn;
            result.ExecuteNonQuery();
        }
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
        using var cmd = Command(db, "SELECT fixture,input_hash,output_hash,reason FROM demo_result WHERE run_id=$id ORDER BY fixture",
            ("$id", id.ToString("N")));
        using var rows = cmd.ExecuteReader();
        var results = new List<DemoResult>();
        while (rows.Read())
        {
            var result = new DemoResult((DemoFixtureId)rows.GetInt32(0), rows.IsDBNull(1) ? null : rows.GetString(1),
                rows.IsDBNull(2) ? null : rows.GetString(2), rows.GetString(3));
            if (result.OutputHash is string hash)
            {
                try { ReadVerified(Path.Combine(DirectoryFor(published, id), result.Name), result.FixtureId, hash); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
                {
                    result = result with { OutputHash = null, Reason = "Không tìm thấy đầu ra nguyên vẹn." };
                }
            }
            results.Add(result);
        }
        return new DemoRun(id, results);
    }

    public DemoLease PrepareView(DemoRun expected)
    {
        using var db = Open();
        if (ActiveLeaseId(db) is not null)
            throw new InvalidOperationException("Đóng phiên Windows Sandbox trước khi mở nhóm khác.");
        var displayed = expected.Results.Where(item => item.CanOpen)
            .Select(item => (item.FixtureId, item.OutputHash)).ToHashSet();
        var eligible = ReadRun(db, expected.Id).Results.Where(item => item.CanOpen).ToArray();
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
                ("$id", id.ToString("N")), ("$run", expected.Id.ToString("N")), ("$time", Now()), ("$count", eligible.Length));
            cmd.ExecuteNonQuery();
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

    static Guid? ActiveLeaseId(SqliteConnection db)
    {
        using var cmd = Command(db, "SELECT id FROM demo_view WHERE status IN ('Prepared','LaunchRequested') LIMIT 1");
        return cmd.ExecuteScalar() is string id ? Guid.ParseExact(id, "N") : null;
    }

    public void RecordLaunchRequested(Guid id) => ChangeLease(id, "LaunchRequested", remove: false);

    public void RecordLaunchFailed(Guid id) => ChangeLease(id, "Failed", remove: true);

    internal bool TryConfirmViewClosed(Guid id, SandboxSessionState state, DateTimeOffset now)
    {
        if (state != SandboxSessionState.NoRunning) return false;
        using var db = Open();
        using var cmd = Command(db, """
            SELECT COALESCE(requested,time) FROM demo_view
            WHERE id=$id AND status IN ('Prepared','LaunchRequested')
            """, ("$id", id.ToString("N")));
        if (cmd.ExecuteScalar() is not string timestamp ||
            !DateTimeOffset.TryParseExact(timestamp, "O", CultureInfo.InvariantCulture, DateTimeStyles.None, out var started) ||
            now - started < SandboxStartupGrace)
            return false;
        ChangeLease(id, "Closed", remove: true);
        return true;
    }

    void ChangeLease(Guid id, string status, bool remove)
    {
        using var db = Open();
        using var cmd = Command(db, """
            UPDATE demo_view SET status=$status,
                requested=CASE WHEN $status='LaunchRequested' THEN $now ELSE requested END
            WHERE id=$id AND status IN ('Prepared','LaunchRequested')
            """, ("$status", status), ("$id", id.ToString("N")), ("$now", Now()));
        if (cmd.ExecuteNonQuery() == 0 || !remove) return;
        DeleteDirectory(DirectoryFor(shares, id));
        if (HasLegacyShareRoot()) DeleteDirectory(DirectoryFor(legacyShares, id));
    }

    public DataTable GetHistory()
    {
        using var db = Open();
        using var cmd = Command(db, """
            SELECT r.time AS 'Giờ UTC', r.id AS 'Phiên', d.fixture AS 'Mẫu', d.reason AS 'Kết quả',
                   d.input_hash AS 'SHA-256 đầu vào', d.output_hash AS 'SHA-256 đầu ra',
                   CASE WHEN d.output_hash IS NULL THEN '' ELSE COALESCE((SELECT CASE
                        WHEN v.status='Closed' AND v.requested IS NOT NULL THEN 'Đã yêu cầu mở · Đã xác nhận đóng'
                        WHEN v.status='Closed' THEN 'Đã xác nhận đóng'
                        WHEN v.status='Failed' THEN 'Yêu cầu mở thất bại'
                        WHEN v.requested IS NOT NULL THEN 'Đã yêu cầu mở'
                        ELSE 'Đang chờ xác nhận' END
                     FROM demo_view v WHERE v.run_id=r.id ORDER BY v.time DESC LIMIT 1), '') END AS 'Windows Sandbox'
            FROM demo_run r JOIN demo_result d ON d.run_id=r.id
            ORDER BY r.time DESC,d.fixture LIMIT 1000
            """);
        using var rows = cmd.ExecuteReader();
        var table = new DataTable();
        foreach (string name in new[] { "Giờ UTC", "Phiên", "Tệp", "Kết quả",
            "SHA-256 đầu vào", "SHA-256 đầu ra", "Windows Sandbox" })
            table.Columns.Add(name, typeof(string));
        while (rows.Read())
        {
            string name = DemoFixtures.Get((DemoFixtureId)rows.GetInt32(2)).Name;
            table.Rows.Add(rows.GetString(0), rows.GetString(1), name, rows.GetString(3),
                rows.GetValue(4), rows.GetValue(5), rows.GetString(6));
        }
        return table;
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
