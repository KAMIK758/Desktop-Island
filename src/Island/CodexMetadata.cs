using System.Globalization;
using System.Security.Cryptography;
using System.Runtime.InteropServices;

namespace Island;

/// <summary>
/// Metadata projection for the Windows desktop's paginated history format. Re-check the
/// foreground account on every snapshot. Only an opaque, process-local comparison
/// key leaves the identity check. No message, result, command or token is selected.
/// </summary>
internal static class CodexMetadata
{
    internal sealed record Snapshot(string Owner, List<CodexTaskRow> Rows, List<CodexQuotaFile> QuotaFiles);

    // Desktop may reuse a renderer while switching profiles. Compare its entire
    // binding, never the renderer name alone. This key is never persisted.
    private static readonly byte[] OwnerKey = RandomNumberGenerator.GetBytes(32);
    private const string Scope = """
        WITH owner AS (
          SELECT json_extract(value,'$') AS stamp FROM ui.settings
          WHERE scope='global' AND key='electron-renderer-content-owner' AND json_type(value)='text'
        ), identity AS (
          SELECT stamp, json_extract(j.key,'$[0]') AS acct, json_extract(j.key,'$[1]') AS usr
          FROM owner JOIN ui.settings s ON s.scope='electron-owner-atoms:'||stamp
          JOIN json_each(s.value) j
          WHERE s.key='settings-workspace-owner-v1' AND json_extract(j.key,'$[2]')='local'
        )
        """;

    internal static Snapshot Read(string home, DateTimeOffset now)
    {
        using var db = new ReadOnlyDatabase(Path.Combine(home, "state_5.sqlite"));
        db.Attach("ui", Path.Combine(home, ".codex-global-state.sqlite"));
        db.Attach("hist", Path.Combine(home, "thread_history_1.sqlite"));
        db.Attach("goals", Path.Combine(home, "goals_1.sqlite"));
        db.Attach("queue", Path.Combine(home, "queue_1.sqlite"));
        db.Query("PRAGMA query_only=ON");
        db.Query("PRAGMA trusted_schema=OFF");
        db.Query("BEGIN");
        var owner = "";
        db.Query(Scope + """
            SELECT json_array(stamp,acct,usr) FROM identity
            WHERE length(stamp)>0 AND length(acct)>0 AND length(usr)>0 AND (SELECT count(*) FROM identity)=1
              AND EXISTS (SELECT 1 FROM threads WHERE creator_account_id=acct AND creator_user_id=usr
                AND source='vscode' AND thread_source='user' AND originator='Codex Desktop')
            """, q => owner = q.OwnerFingerprint());
        if (owner.Length == 0) throw new InvalidDataException();

        var rows = new List<CodexTaskRow>();
        var quotaFiles = new List<CodexQuotaFile>();
        var minTime = now.AddHours(-24).ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture);
        // The desktop stores the generated/edited label in 'name'. Its 'title' may
        // contain the original user prompt, so that column is intentionally omitted.
        var sql = Scope + """
            , recent AS (
              SELECT t.id, substr(t.name,1,96) AS label, t.rollout_path, t.updated_at_ms
              FROM threads t JOIN identity i ON t.creator_account_id=i.acct AND t.creator_user_id=i.usr
              WHERE t.archived=0 AND t.source='vscode' AND t.thread_source='user'
                AND t.originator='Codex Desktop' AND t.attached_thread_parent_id IS NULL
                AND t.updated_at_ms >= @since
              ORDER BY t.updated_at_ms DESC LIMIT 64
            )
            SELECT r.id, r.label, r.rollout_path, r.updated_at_ms, h.turn_id, h.status,
              h.started_at, h.completed_at,
              h.error_json IS NULL AND a.item_type='agentMessage' AND
                json_extract(a.item_json,'$.phase')='final_answer',
              -- An async question can be followed by progress updates. Read the
              -- newest input marker for this turn without returning any text.
              CASE WHEN h.error_json IS NOT NULL THEN 0 WHEN h.status='inProgress' THEN (
                SELECT last.item_type='agentMessage'
                FROM hist.thread_items last
                WHERE last.thread_id=r.id AND last.turn_id=h.turn_id
                  AND CASE last.item_type
                    WHEN 'userMessage' THEN 1
                    WHEN 'agentMessage' THEN coalesce(json_array_length(last.item_json,'$.questions'),0)>0
                    ELSE 0 END
                ORDER BY last.rollout_ordinal DESC LIMIT 1
              ) WHEN h.status='completed' AND a.item_type='agentMessage'
                THEN coalesce(json_array_length(a.item_json,'$.questions'),0)>0 ELSE 0 END,
              EXISTS (SELECT 1 FROM queue.queued_items q WHERE q.thread_id=r.id),
              g.goal_id, g.status, g.updated_at_ms
            FROM recent r
            LEFT JOIN hist.thread_turns h ON h.thread_id=r.id AND h.rollout_ordinal=(
                SELECT max(h1.rollout_ordinal) FROM hist.thread_turns h1 WHERE h1.thread_id=r.id)
            LEFT JOIN hist.thread_items a ON a.thread_id=h.thread_id AND a.turn_id=h.turn_id
                                        AND a.item_id=h.final_agent_item_id
            LEFT JOIN goals.thread_goals g ON g.thread_id=r.id
            ORDER BY r.updated_at_ms DESC
            """;
        db.Query(sql.Replace("@since", minTime, StringComparison.Ordinal), q =>
        {
            var label = q.Text(1).Replace('\n', ' ').Replace('\r', ' ').Trim();
            var thread = q.Text(0);
            quotaFiles.Add(new(thread, q.Text(2), q.Integer(3)));
            rows.Add(new(thread, label.Length == 0 ? "Codex 任务" : label, q.Integer(3),
                q.Text(4), q.Text(5), q.Integer(6), q.Integer(7), q.Integer(8) == 1, q.Integer(9) == 1,
                q.Integer(10) == 1, q.Text(11), q.Text(12), q.Integer(13)));
        });
        // Extend only the quota inputs. Keep the same verified identity and read
        // transaction, with an independent limit so neither group crowds out
        // the other. Never select titles, turns or messages for a child thread.
        // Desktop uses both structured source types even when thread_source
        // isn't "subagent". Most ordinary source strings aren't JSON.
        var background = Scope + """
            SELECT t.id, t.rollout_path, t.updated_at_ms
            FROM threads t JOIN identity i ON t.creator_account_id=i.acct AND t.creator_user_id=i.usr
            WHERE t.archived=0 AND t.originator='Codex Desktop' AND t.updated_at_ms >= @since
              AND CASE WHEN json_valid(t.source) THEN
                json_type(t.source,'$.subagent.thread_spawn')='object' OR
                json_type(t.source,'$.subagent.other') IN ('text','object')
              ELSE 0 END
            ORDER BY t.updated_at_ms DESC LIMIT 64
            """;
        db.Query(background.Replace("@since", minTime, StringComparison.Ordinal), q =>
            quotaFiles.Add(new(q.Text(0), q.Text(1), q.Integer(2))));
        db.Query("COMMIT");
        return new(owner, rows, quotaFiles);
    }

    // The system SQLite library is included with Windows. Short-lived SELECT-only
    // transactions avoid holding open history files or blocking desktop checkpoints.
    private sealed class ReadOnlyDatabase : IDisposable
    {
        private IntPtr db, statement;
        public ReadOnlyDatabase(string path)
        {
            const int ReadOnly = 1, Uri = 64;
            var rc = sqlite3_open_v2(FileUri(path), out db, ReadOnly | Uri, IntPtr.Zero);
            if (rc != 0) { Dispose(); throw new IOException(); }
            sqlite3_busy_timeout(db, 100);
        }

        private static string FileUri(string path)
        {
            if (!File.Exists(path) || File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
                throw new IOException();
            return new Uri(Path.GetFullPath(path)).AbsoluteUri + "?mode=ro";
        }

        internal void Attach(string name, string path)
            => Query("ATTACH DATABASE '" + FileUri(path).Replace("'", "''", StringComparison.Ordinal) + "' AS " + name);

        internal void Query(string sql, Action<ReadOnlyDatabase>? row = null)
        {
            if (sqlite3_prepare_v2(db, sql, -1, out statement, IntPtr.Zero) != 0) throw new IOException(Marshal.PtrToStringUTF8(sqlite3_errmsg(db)));
            try
            {
                int result;
                while ((result = sqlite3_step(statement)) == 100) row?.Invoke(this);
                if (result != 101) throw new IOException(Marshal.PtrToStringUTF8(sqlite3_errmsg(db)));
            }
            finally { sqlite3_finalize(statement); statement = IntPtr.Zero; }
        }
        internal string OwnerFingerprint()
        {
            var text = sqlite3_column_text(statement, 0);
            int size = sqlite3_column_bytes(statement, 0);
            if (text == IntPtr.Zero || size is <= 0 or > 16384) throw new InvalidDataException();
            var bytes = new byte[size];
            try
            {
                Marshal.Copy(text, bytes, 0, size);
                return Convert.ToHexString(HMACSHA256.HashData(OwnerKey, bytes));
            }
            finally { CryptographicOperations.ZeroMemory(bytes); }
        }
        internal string Text(int c) => Marshal.PtrToStringUTF8(sqlite3_column_text(statement, c)) ?? "";
        internal long Integer(int c) => sqlite3_column_int64(statement, c);
        public void Dispose() { if (db != IntPtr.Zero) sqlite3_close(db); db = IntPtr.Zero; }

        private const string Lib = "winsqlite3.dll";
        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr sqlite3_errmsg(IntPtr db);
        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_open_v2([MarshalAs(UnmanagedType.LPUTF8Str)] string path, out IntPtr db, int flags, IntPtr vfs);
        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_busy_timeout(IntPtr db, int milliseconds);
        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_prepare_v2(IntPtr db, [MarshalAs(UnmanagedType.LPUTF8Str)] string sql, int length, out IntPtr result, IntPtr tail);
        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_step(IntPtr statement);
        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr sqlite3_column_text(IntPtr statement, int col);
        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_column_bytes(IntPtr statement, int col);
        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        private static extern long sqlite3_column_int64(IntPtr statement, int col);
        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_finalize(IntPtr statement);
        [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
        private static extern int sqlite3_close(IntPtr db);
    }
}
