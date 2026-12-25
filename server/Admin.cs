using MySqlConnector;

namespace YuetuApi;

public static class AdminEndpoints
{
    public static void MapAdmin(this WebApplication app)
    {
        app.MapGet("/admin", (IConfiguration config) =>
        {
            var key = AdminKey(config);
            if (string.IsNullOrEmpty(key))
            {
                return Results.Text("未配置环境变量 ADMIN_KEY，无法启用管理页", "text/plain; charset=utf-8", statusCode: 503);
            }
            return Results.Content(AdminPage, "text/html; charset=utf-8");
        });

        app.MapGet("/admin/api/letters", async (Database db, HttpContext ctx, IConfiguration config, string? filter, string? q) =>
        {
            if (!Authorized(ctx, config)) return Results.Unauthorized();

            var mode = string.IsNullOrWhiteSpace(filter) ? "all" : filter.Trim();
            var keyword = (q ?? string.Empty).Trim();

            await using var conn = await db.OpenAsync();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                SELECT l.id, l.nickname, l.content, l.mood, l.like_count, l.reply_count, l.status, l.created_at,
                       (SELECT COUNT(*) FROM letter_reports r WHERE r.letter_id = l.id) AS report_count
                FROM letters l
                WHERE (@q = '' OR l.content LIKE CONCAT('%', @q, '%') OR l.nickname LIKE CONCAT('%', @q, '%'))
                  AND (@mode = 'all'
                       OR (@mode = 'reported' AND EXISTS(SELECT 1 FROM letter_reports r WHERE r.letter_id = l.id))
                       OR (@mode = 'hidden' AND l.status = 0))
                ORDER BY l.id DESC
                LIMIT 200
                """;
            cmd.Parameters.AddWithValue("@q", keyword);
            cmd.Parameters.AddWithValue("@mode", mode);

            var items = new List<object>();
            await using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                items.Add(new
                {
                    id = reader.GetInt64("id"),
                    nickname = reader.GetString("nickname"),
                    content = reader.GetString("content"),
                    mood = reader.GetString("mood"),
                    likeCount = reader.GetInt32("like_count"),
                    replyCount = reader.GetInt32("reply_count"),
                    hidden = Convert.ToInt32(reader["status"]) == 0,
                    reportCount = Convert.ToInt32(reader["report_count"]),
                    createdAt = DateTime.SpecifyKind(reader.GetDateTime("created_at"), DateTimeKind.Utc)
                });
            }
            return Results.Ok(new { items });
        });

        app.MapPost("/admin/api/letters/{id:long}/hide", async (Database db, HttpContext ctx, IConfiguration config, long id, HideRequest request) =>
        {
            if (!Authorized(ctx, config)) return Results.Unauthorized();

            await using var conn = await db.OpenAsync();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE letters SET status = @status WHERE id = @id";
            cmd.Parameters.AddWithValue("@status", request.Hidden ? 0 : 1);
            cmd.Parameters.AddWithValue("@id", id);
            var affected = await cmd.ExecuteNonQueryAsync();
            return affected == 0 ? Results.NotFound(new { message = "信件不存在" }) : Results.Ok(new { hidden = request.Hidden });
        });

        app.MapGet("/admin/api/replies", async (Database db, HttpContext ctx, IConfiguration config, string? q) =>
        {
            if (!Authorized(ctx, config)) return Results.Unauthorized();

            var keyword = (q ?? string.Empty).Trim();
            await using var conn = await db.OpenAsync();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                SELECT r.id, r.letter_id, r.nickname, r.content, r.status, r.created_at, l.content AS letter_content
                FROM letter_replies r
                LEFT JOIN letters l ON l.id = r.letter_id
                WHERE (@q = '' OR r.content LIKE CONCAT('%', @q, '%') OR r.nickname LIKE CONCAT('%', @q, '%'))
                ORDER BY r.id DESC
                LIMIT 200
                """;
            cmd.Parameters.AddWithValue("@q", keyword);

            var items = new List<object>();
            await using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                items.Add(new
                {
                    id = reader.GetInt64("id"),
                    letterId = reader.GetInt64("letter_id"),
                    nickname = reader.GetString("nickname"),
                    content = reader.GetString("content"),
                    hidden = Convert.ToInt32(reader["status"]) == 0,
                    createdAt = DateTime.SpecifyKind(reader.GetDateTime("created_at"), DateTimeKind.Utc),
                    letterContent = reader.IsDBNull(reader.GetOrdinal("letter_content")) ? string.Empty : reader.GetString("letter_content")
                });
            }
            return Results.Ok(new { items });
        });

        app.MapPost("/admin/api/replies/{id:long}/hide", async (Database db, HttpContext ctx, IConfiguration config, long id, HideRequest request) =>
        {
            if (!Authorized(ctx, config)) return Results.Unauthorized();

            await using var conn = await db.OpenAsync();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE letter_replies SET status = @status WHERE id = @id";
            cmd.Parameters.AddWithValue("@status", request.Hidden ? 0 : 1);
            cmd.Parameters.AddWithValue("@id", id);
            var affected = await cmd.ExecuteNonQueryAsync();
            return affected == 0 ? Results.NotFound(new { message = "回信不存在" }) : Results.Ok(new { hidden = request.Hidden });
        });

        app.MapGet("/admin/api/reports", async (Database db, HttpContext ctx, IConfiguration config) =>
        {
            if (!Authorized(ctx, config)) return Results.Unauthorized();

            await using var conn = await db.OpenAsync();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                SELECT r.id, r.letter_id, r.reason, r.created_at, l.content AS letter_content, l.status AS letter_status
                FROM letter_reports r
                LEFT JOIN letters l ON l.id = r.letter_id
                ORDER BY r.id DESC
                LIMIT 200
                """;

            var items = new List<object>();
            await using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                items.Add(new
                {
                    id = reader.GetInt64("id"),
                    letterId = reader.GetInt64("letter_id"),
                    reason = reader.GetString("reason"),
                    createdAt = DateTime.SpecifyKind(reader.GetDateTime("created_at"), DateTimeKind.Utc),
                    letterContent = reader.IsDBNull(reader.GetOrdinal("letter_content")) ? string.Empty : reader.GetString("letter_content"),
                    letterHidden = !reader.IsDBNull(reader.GetOrdinal("letter_status")) && Convert.ToInt32(reader["letter_status"]) == 0
                });
            }
            return Results.Ok(new { items });
        });

        app.MapPost("/admin/api/seed", async (Database db, HttpContext ctx, IConfiguration config) =>
        {
            if (!Authorized(ctx, config)) return Results.Unauthorized();

            await using var conn = await db.OpenAsync();
            await using var tx = await conn.BeginTransactionAsync();

            await ExecAsync(conn, tx, "DELETE r FROM letter_replies r JOIN letters l ON l.id = r.letter_id WHERE l.open_id LIKE 'seed-%'");
            await ExecAsync(conn, tx, "DELETE ll FROM letter_likes ll JOIN letters l ON l.id = ll.letter_id WHERE l.open_id LIKE 'seed-%'");
            await ExecAsync(conn, tx, "DELETE FROM letters WHERE open_id LIKE 'seed-%'");

            var created = new List<long>();
            for (var i = 0; i < SeedData.Letters.Length; i++)
            {
                var item = SeedData.Letters[i];
                await using var cmd = conn.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText = """
                    INSERT INTO letters (open_id, nickname, content, mood, like_count, reply_count, status, is_public, created_at)
                    VALUES (@openId, @nickname, @content, @mood, @likes, 0, 1, 1, @createdAt)
                    """;
                cmd.Parameters.AddWithValue("@openId", $"seed-letter-{i + 1}");
                cmd.Parameters.AddWithValue("@nickname", item.Nickname);
                cmd.Parameters.AddWithValue("@content", item.Content);
                cmd.Parameters.AddWithValue("@mood", item.Mood);
                cmd.Parameters.AddWithValue("@likes", item.Likes);
                cmd.Parameters.AddWithValue("@createdAt", DateTime.UtcNow.AddHours(-item.HoursAgo));
                await cmd.ExecuteNonQueryAsync();
                created.Add(cmd.LastInsertedId);
            }

            var replyCount = 0;
            foreach (var reply in SeedData.Replies)
            {
                if (reply.LetterIndex < 0 || reply.LetterIndex >= created.Count) continue;
                await using var cmd = conn.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText = """
                    INSERT INTO letter_replies (letter_id, open_id, nickname, content, status, created_at)
                    VALUES (@letterId, @openId, @nickname, @content, 1, @createdAt)
                    """;
                cmd.Parameters.AddWithValue("@letterId", created[reply.LetterIndex]);
                cmd.Parameters.AddWithValue("@openId", $"seed-reply-{replyCount + 1}");
                cmd.Parameters.AddWithValue("@nickname", reply.Nickname);
                cmd.Parameters.AddWithValue("@content", reply.Content);
                cmd.Parameters.AddWithValue("@createdAt", DateTime.UtcNow.AddHours(-reply.HoursAgo));
                await cmd.ExecuteNonQueryAsync();
                replyCount++;
            }

            await ExecAsync(conn, tx, "UPDATE letters SET reply_count = (SELECT COUNT(*) FROM letter_replies r WHERE r.letter_id = letters.id AND r.status = 1) WHERE open_id LIKE 'seed-%'");
            await tx.CommitAsync();

            return Results.Ok(new { letters = created.Count, replies = replyCount });
        });
    }

    private static async Task ExecAsync(MySqlConnection conn, MySqlTransaction tx, string sql)
    {
        await using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = sql;
        await cmd.ExecuteNonQueryAsync();
    }

    private static string? AdminKey(IConfiguration config)
    {
        var fromEnv = Environment.GetEnvironmentVariable("ADMIN_KEY");
        if (!string.IsNullOrWhiteSpace(fromEnv)) return fromEnv;
        var fromConfig = config["Admin:Key"];
        return string.IsNullOrWhiteSpace(fromConfig) ? null : fromConfig;
    }

    private static bool Authorized(HttpContext ctx, IConfiguration config)
    {
        var expected = AdminKey(config);
        if (string.IsNullOrEmpty(expected)) return false;
        var provided = ctx.Request.Query["key"].FirstOrDefault() ?? ctx.Request.Headers["X-Admin-Key"].FirstOrDefault();
        return string.Equals(provided, expected, StringComparison.Ordinal);
    }

    internal sealed record HideRequest(bool Hidden);

    private const string AdminPage = """
<!DOCTYPE html>
<html lang="zh-CN">
<head>
<meta charset="utf-8" />
<meta name="viewport" content="width=device-width, initial-scale=1" />
<title>悦途信箱 · 内容管理</title>
<style>
  * { box-sizing: border-box; }
  body { margin: 0; font-family: -apple-system, "PingFang SC", "Microsoft YaHei", sans-serif; background: #FBF4E6; color: #4A3F35; }
  header { padding: 18px 24px; background: #FFFDF8; border-bottom: 1px solid #EFE3D2; display: flex; align-items: center; gap: 16px; flex-wrap: wrap; }
  h1 { font-size: 18px; margin: 0 12px 0 0; }
  .tabs { display: flex; gap: 8px; }
  .tab { padding: 7px 16px; border-radius: 999px; border: 1px solid #EADFCF; background: #fff; cursor: pointer; font-size: 13px; color: #6B5C4C; }
  .tab.active { background: #4A3F35; border-color: #4A3F35; color: #FDF2DE; }
  input[type=search] { padding: 8px 14px; border: 1px solid #EADFCF; border-radius: 999px; min-width: 240px; font-size: 13px; outline: none; }
  main { padding: 20px 24px 60px; }
  .card { background: #FFFDF8; border: 1px solid #F0E5D4; border-radius: 14px; padding: 16px 18px; margin-bottom: 14px; }
  .meta { font-size: 12px; color: #A6988A; display: flex; gap: 12px; flex-wrap: wrap; align-items: center; }
  .content { margin: 10px 0; font-size: 14px; line-height: 1.7; white-space: pre-wrap; word-break: break-word; }
  .tag { padding: 2px 10px; border-radius: 999px; background: #FCE9D2; color: #C98A4B; }
  .tag.red { background: #FBE0DC; color: #C4523F; }
  .tag.grey { background: #EFE9E0; color: #8C7A66; }
  button { padding: 6px 14px; border-radius: 8px; border: 1px solid #EADFCF; background: #fff; cursor: pointer; font-size: 13px; color: #6B5C4C; }
  button.danger { border-color: #E8B4AC; color: #C4523F; }
  .actions { display: flex; gap: 8px; margin-top: 8px; }
  .empty { text-align: center; color: #A6988A; padding: 60px 0; font-size: 14px; }
  .err { color: #C4523F; padding: 20px 24px; }
</style>
</head>
<body>
<header>
  <h1>悦途信箱 · 内容管理</h1>
  <div class="tabs">
    <div class="tab active" data-tab="reported">举报</div>
    <div class="tab" data-tab="all">全部信件</div>
    <div class="tab" data-tab="hidden">已隐藏</div>
    <div class="tab" data-tab="replies">回信</div>
  </div>
  <input type="search" id="q" placeholder="搜索内容或花名，回车确认" />
  <button id="seed" onclick="runSeed()">导入示例数据</button>
</header>
<main id="list"><div class="empty">加载中…</div></main>
<script>
const key = new URLSearchParams(location.search).get('key') || '';
async function runSeed() {
  if (!confirm('将写入 27 封信和 12 条回信；重复导入会先替换旧的示例数据。继续？')) return;
  try {
    const r = await api('/admin/api/seed', { method: 'POST' });
    alert('导入完成：' + r.letters + ' 封信，' + r.replies + ' 条回信');
    location.reload();
  } catch (e) {
    alert(e.message);
  }
}
let tab = 'reported';
const list = document.getElementById('list');
const qInput = document.getElementById('q');

function esc(s) {
  return String(s == null ? '' : s).replace(/[&<>"']/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c]));
}
function fmt(t) {
  if (!t) return '';
  const d = new Date(t);
  if (isNaN(d.getTime())) return t;
  const p = n => String(n).padStart(2, '0');
  return d.getFullYear() + '-' + p(d.getMonth() + 1) + '-' + p(d.getDate()) + ' ' + p(d.getHours()) + ':' + p(d.getMinutes());
}
async function api(path, options) {
  const url = path + (path.includes('?') ? '&' : '?') + 'key=' + encodeURIComponent(key);
  const res = await fetch(url, options);
  if (res.status === 401) throw new Error('密钥不正确，请检查 ADMIN_KEY 与 URL 里的 key');
  if (!res.ok) throw new Error('请求失败 ' + res.status);
  return res.json();
}
function letterCard(item) {
  return `<div class="card">
    <div class="meta">
      <strong>#${item.id}</strong>
      <span>${esc(item.nickname)}</span>
      <span class="tag">${esc(item.mood)}</span>
      <span>👍 ${item.likeCount} · 💬 ${item.replyCount}</span>
      ${item.reportCount ? `<span class="tag red">举报 ${item.reportCount}</span>` : ''}
      ${item.hidden ? '<span class="tag grey">已隐藏</span>' : ''}
      <span>${fmt(item.createdAt)}</span>
    </div>
    <div class="content">${esc(item.content)}</div>
    <div class="actions">
      <button data-letter="${item.id}" data-hidden="${item.hidden ? '1' : '0'}" class="${item.hidden ? '' : 'danger'}">${item.hidden ? '恢复展示' : '隐藏这封信'}</button>
    </div>
  </div>`;
}
function replyCard(item) {
  return `<div class="card">
    <div class="meta">
      <strong>回信 #${item.id}</strong>
      <span>对应信件 #${item.letterId}</span>
      <span>${esc(item.nickname)}</span>
      ${item.hidden ? '<span class="tag grey">已隐藏</span>' : ''}
      <span>${fmt(item.createdAt)}</span>
    </div>
    <div class="content">${esc(item.content)}</div>
    <div class="content" style="color:#A6988A;font-size:13px;border-top:1px dashed #EFE3D2;padding-top:8px;">原文：${esc(item.letterContent)}</div>
    <div class="actions">
      <button data-reply="${item.id}" data-hidden="${item.hidden ? '1' : '0'}" class="${item.hidden ? '' : 'danger'}">${item.hidden ? '恢复回信' : '隐藏回信'}</button>
    </div>
  </div>`;
}
function reportCard(item) {
  return `<div class="card">
    <div class="meta">
      <strong>举报 #${item.id}</strong>
      <span>信件 #${item.letterId}</span>
      <span class="tag red">${esc(item.reason)}</span>
      ${item.letterHidden ? '<span class="tag grey">信件已隐藏</span>' : ''}
      <span>${fmt(item.createdAt)}</span>
    </div>
    <div class="content">${esc(item.letterContent)}</div>
    <div class="actions">
      <button data-letter="${item.letterId}" data-hidden="${item.letterHidden ? '1' : '0'}" class="${item.letterHidden ? '' : 'danger'}">${item.letterHidden ? '恢复信件' : '隐藏该信件'}</button>
    </div>
  </div>`;
}
async function load() {
  list.innerHTML = '<div class="empty">加载中…</div>';
  try {
    const q = qInput.value.trim();
    if (tab === 'replies') {
      const data = await api('/admin/api/replies?q=' + encodeURIComponent(q));
      list.innerHTML = data.items.length ? data.items.map(replyCard).join('') : '<div class="empty">没有回信</div>';
    } else if (tab === 'reported') {
      const data = await api('/admin/api/reports');
      list.innerHTML = data.items.length ? data.items.map(reportCard).join('') : '<div class="empty">没有举报，很干净</div>';
    } else {
      const data = await api('/admin/api/letters?filter=' + tab + '&q=' + encodeURIComponent(q));
      list.innerHTML = data.items.length ? data.items.map(letterCard).join('') : '<div class="empty">没有数据</div>';
    }
  } catch (err) {
    list.innerHTML = '<div class="err">' + esc(err.message) + '</div>';
  }
}
list.addEventListener('click', async (e) => {
  const btn = e.target.closest('button');
  if (!btn) return;
  const hidden = btn.dataset.hidden === '1' ? false : true;
  try {
    if (btn.dataset.reply) {
      await api('/admin/api/replies/' + btn.dataset.reply + '/hide', {
        method: 'POST', headers: { 'content-type': 'application/json' }, body: JSON.stringify({ hidden })
      });
    } else if (btn.dataset.letter) {
      await api('/admin/api/letters/' + btn.dataset.letter + '/hide', {
        method: 'POST', headers: { 'content-type': 'application/json' }, body: JSON.stringify({ hidden })
      });
    }
    load();
  } catch (err) {
    alert(err.message);
  }
});
document.querySelectorAll('.tab').forEach(el => el.addEventListener('click', () => {
  document.querySelectorAll('.tab').forEach(t => t.classList.remove('active'));
  el.classList.add('active');
  tab = el.dataset.tab;
  load();
}));
qInput.addEventListener('keydown', e => { if (e.key === 'Enter') load(); });
load();
</script>
</body>
</html>
""";
}
