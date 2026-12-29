using System.Runtime.InteropServices;
static class History
{
    const string lib = "winsqlite3.dll";
    [DllImport(lib)] static extern int sqlite3_open16([MarshalAs(UnmanagedType.LPWStr)] string file, out IntPtr db);
    [DllImport(lib)] static extern int sqlite3_close(IntPtr db);
    delegate int Callback(IntPtr arg, int count, IntPtr values, IntPtr names);
    [DllImport(lib)] static extern int sqlite3_exec(IntPtr db, [MarshalAs(UnmanagedType.LPUTF8Str)] string sql, Callback cb, IntPtr arg, IntPtr err);
    public static List<Scan> Query(Scan add = null)
    {
        Directory.CreateDirectory(Engine.Home);
        var list = new List<Scan>();
        int rc = sqlite3_open16(Path.Combine(Engine.Home, "history.db"), out var db);
        try
        {
            if (rc != 0) throw new IOException("SQLite open failed");
            var sql = "PRAGMA busy_timeout=3000;CREATE TABLE IF NOT EXISTS scans(id TEXT PRIMARY KEY,data TEXT);";
            sql += add == null ? "SELECT data FROM scans ORDER BY rowid DESC LIMIT 100;" : "INSERT INTO scans VALUES('" + add.Id + "','" + JsonSerializer.Serialize(add).Replace("'", "''") + "');";
            Callback cb = (_, _, v, _) => { try { var json = Marshal.PtrToStringUTF8(Marshal.ReadIntPtr(v)); if (json.StartsWith("{")) list.Add(JsonSerializer.Deserialize<Scan>(json)); return 0; } catch { return 1; } };
            if (sqlite3_exec(db, sql, cb, 0, 0) != 0) throw new IOException("SQLite query failed");
            return list;
        }
        finally { sqlite3_close(db); }
    }
    public static IEnumerable<string> Compare(Scan a, Scan b)
    {
        var keys = a.Rows.Concat(b.Rows).Select(r => (r.Component, r.Issue)).Distinct();
        foreach (var key in keys)
        {
            string Values(Scan s) => string.Join("; ", s.Rows.Where(r => (r.Component, r.Issue) == key).Select(x => x.Severity + " " + x.Value));
            var x = Values(a); var y = Values(b);
            if (x != y) yield return $"{key.Component} / {key.Issue} • {(x == "" ? "New" : y == "" ? "No longer observed" : "Changed")}\n{x} → {y}";
        }
    }
}
