using MySqlConnector;
using YuetuApi;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton<Database>();
builder.Services.AddHttpClient<ContentGuard>();

var app = builder.Build();

try
{
    await app.Services.GetRequiredService<Database>().EnsureSchemaAsync();
    app.Logger.LogInformation("数据表检查完成");
}
catch (Exception ex)
{
    app.Logger.LogError(ex, "数据表初始化失败，服务继续启动");
}

app.MapGet("/api/health", () => Results.Ok(new { ok = true, now = DateTime.UtcNow }));

// 内容管理页（/admin?key=ADMIN_KEY）
app.MapAdmin();

// 信箱墙（公开信件列表）
app.MapGet("/api/letters", async (Database db, HttpContext ctx, string? mood, int page = 1, int pageSize = 10) =>
{
    page = Math.Max(1, page);
    pageSize = Math.Clamp(pageSize, 1, 30);
    // 列表是公开可读的：拿不到 openid 时用空串参与 liked 判断（结果恒为 false）
    TryOpenId(ctx, out var openId);
    var filterMood = NormalizeMood(mood);

    await using var conn = await db.OpenAsync();
    await using var cmd = conn.CreateCommand();
    cmd.CommandText = $"""
        SELECT t.id, t.nickname, t.content, t.mood, t.like_count, t.status, t.created_at,
               (SELECT COUNT(*) FROM letter_replies r WHERE r.letter_id = t.id AND r.status = 1) AS reply_count,
               EXISTS(SELECT 1 FROM letter_likes l WHERE l.letter_id = t.id AND l.open_id = @openId) AS liked,
               (SELECT MAX(r.created_at) FROM letter_replies r WHERE r.letter_id = t.id AND r.status = 1) AS last_reply_at
        FROM letters t
        WHERE t.status = 1 AND t.is_public = 1 {(filterMood is null ? string.Empty : "AND t.mood = @mood")}
        ORDER BY t.id DESC
        LIMIT @limit OFFSET @offset
        """;
    cmd.Parameters.AddWithValue("@openId", openId);
    cmd.Parameters.AddWithValue("@limit", pageSize);
    cmd.Parameters.AddWithValue("@offset", (page - 1) * pageSize);
    if (filterMood is not null)
    {
        cmd.Parameters.AddWithValue("@mood", filterMood);
    }

    var items = new List<LetterDto>();
    await using var reader = await cmd.ExecuteReaderAsync();
    while (await reader.ReadAsync())
    {
        items.Add(ReadLetter(reader));
    }

    return Results.Ok(new { items, page, pageSize, hasMore = items.Count == pageSize });
});

// 我的投递
app.MapGet("/api/letters/mine", async (Database db, HttpContext ctx, int page = 1, int pageSize = 10) =>
{
    // 我的投递属于写/私有操作，没有 openid 直接拒绝
    if (!TryOpenId(ctx, out var openId))
    {
        return Results.Json(new { message = "请从微信小程序内访问" }, statusCode: 401);
    }

    page = Math.Max(1, page);
    pageSize = Math.Clamp(pageSize, 1, 30);

    await using var conn = await db.OpenAsync();
    await using var cmd = conn.CreateCommand();
    cmd.CommandText = """
        SELECT t.id, t.nickname, t.content, t.mood, t.like_count, t.status, t.created_at,
               (SELECT COUNT(*) FROM letter_replies r WHERE r.letter_id = t.id AND r.status = 1) AS reply_count,
               EXISTS(SELECT 1 FROM letter_likes l WHERE l.letter_id = t.id AND l.open_id = @openId) AS liked,
               (SELECT MAX(r.created_at) FROM letter_replies r WHERE r.letter_id = t.id AND r.status = 1) AS last_reply_at
        FROM letters t
        WHERE t.open_id = @openId AND t.status <> 2
        ORDER BY t.id DESC
        LIMIT @limit OFFSET @offset
        """;
    cmd.Parameters.AddWithValue("@openId", openId);
    cmd.Parameters.AddWithValue("@limit", pageSize);
    cmd.Parameters.AddWithValue("@offset", (page - 1) * pageSize);

    var items = new List<LetterDto>();
    await using var reader = await cmd.ExecuteReaderAsync();
    while (await reader.ReadAsync())
    {
        items.Add(ReadLetter(reader));
    }

    return Results.Ok(new { items, page, pageSize, hasMore = items.Count == pageSize });
});

// 信件详情（含回信）
app.MapGet("/api/letters/{id:long}", async (Database db, HttpContext ctx, long id) =>
{
    // 详情也是公开可读的：拿不到 openid 时用空串参与作者判断（隐藏信件一律 404）
    TryOpenId(ctx, out var openId);
    await using var conn = await db.OpenAsync();

    LetterDto? letter = null;
    await using (var cmd = conn.CreateCommand())
    {
        cmd.CommandText = """
            SELECT t.id, t.nickname, t.content, t.mood, t.like_count, t.status, t.created_at,
                   (SELECT COUNT(*) FROM letter_replies r WHERE r.letter_id = t.id AND r.status = 1) AS reply_count,
                   EXISTS(SELECT 1 FROM letter_likes l WHERE l.letter_id = t.id AND l.open_id = @openId) AS liked,
                   (SELECT MAX(r.created_at) FROM letter_replies r WHERE r.letter_id = t.id AND r.status = 1) AS last_reply_at
            FROM letters t
            WHERE t.id = @id AND t.status <> 2 AND ((t.status = 1 AND t.is_public = 1) OR t.open_id = @openId)
            """;
        cmd.Parameters.AddWithValue("@id", id);
        cmd.Parameters.AddWithValue("@openId", openId);
        await using var reader = await cmd.ExecuteReaderAsync();
        if (await reader.ReadAsync())
        {
            letter = ReadLetter(reader);
        }
    }

    if (letter is null)
    {
        return Results.NotFound(new { message = "这封信已经不在了" });
    }

    var replies = new List<ReplyDto>();
    await using (var cmd = conn.CreateCommand())
    {
        cmd.CommandText = """
            SELECT id, nickname, content, created_at
            FROM letter_replies
            WHERE letter_id = @id AND status = 1
            ORDER BY id ASC
            LIMIT 100
            """;
        cmd.Parameters.AddWithValue("@id", id);
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            replies.Add(new ReplyDto(
                reader.GetInt64("id"),
                reader.GetString("nickname"),
                reader.GetString("content"),
                // MySQL 的 DATETIME 是裸时间，显式标记为 UTC 让 JSON 输出带 Z
                DateTime.SpecifyKind(reader.GetDateTime("created_at"), DateTimeKind.Utc)));
        }
    }

    return Results.Ok(new { letter, replies });
});

// 投递一封信
app.MapPost("/api/letters", async (Database db, ContentGuard guard, HttpContext ctx, CreateLetterRequest request) =>
{
    var content = (request.Content ?? string.Empty).Trim();
    if (content.Length < 5 || content.Length > 1000)
    {
        return Results.BadRequest(new { message = "信件内容需在 5 到 1000 字之间" });
    }

    var mood = NormalizeMood(request.Mood) ?? "calm";
    if (!TryOpenId(ctx, out var openId))
    {
        return Results.Json(new { message = "请从微信小程序内访问" }, statusCode: 401);
    }

    var rejected = await guard.CheckAsync(content, openId);
    if (rejected is not null)
    {
        return Results.BadRequest(new { message = rejected });
    }

    await using var conn = await db.OpenAsync();

    // 投递限频：同一 open_id 北京时间的当天（不含已撤回的信）已投递满 10 封就不再写入
    var dayStartUtc = DateTime.UtcNow.AddHours(8).Date.AddHours(-8);
    await using (var counter = conn.CreateCommand())
    {
        counter.CommandText = """
            SELECT COUNT(*) FROM letters
            WHERE open_id = @openId AND created_at >= @dayStart AND status <> 2
            """;
        counter.Parameters.AddWithValue("@openId", openId);
        counter.Parameters.AddWithValue("@dayStart", dayStartUtc);
        var todayCount = Convert.ToInt32(await counter.ExecuteScalarAsync() ?? 0);
        if (todayCount >= 10)
        {
            return Results.Json(new { message = "今天投递得有点多，明天再来吧" }, statusCode: 429);
        }
    }

    await using var insert = conn.CreateCommand();
    insert.CommandText = """
        INSERT INTO letters (open_id, nickname, content, mood, is_public, created_at)
        VALUES (@openId, @nickname, @content, @mood, @isPublic, @createdAt)
        """;
    insert.Parameters.AddWithValue("@openId", openId);
    insert.Parameters.AddWithValue("@nickname", ContentGuard.NewNickname());
    insert.Parameters.AddWithValue("@content", content);
    insert.Parameters.AddWithValue("@mood", mood);
    insert.Parameters.AddWithValue("@isPublic", request.IsPublic ? 1 : 0);
    insert.Parameters.AddWithValue("@createdAt", DateTime.UtcNow);
    await insert.ExecuteNonQueryAsync();

    await using var idQuery = conn.CreateCommand();
    idQuery.CommandText = "SELECT LAST_INSERT_ID()";
    var id = Convert.ToInt64(await idQuery.ExecuteScalarAsync());

    return Results.Ok(new { id, mood });
});

// 撤回自己的信（软删除：status 置为 2，不再出现在任何列表与详情里）
app.MapDelete("/api/letters/{id:long}", async (Database db, HttpContext ctx, long id) =>
{
    if (!TryOpenId(ctx, out var openId))
    {
        return Results.Json(new { message = "请从微信小程序内访问" }, statusCode: 401);
    }

    await using var conn = await db.OpenAsync();
    await using var cmd = conn.CreateCommand();
    cmd.CommandText = """
        UPDATE letters SET status = 2
        WHERE id = @id AND open_id = @openId AND status <> 2
        """;
    cmd.Parameters.AddWithValue("@id", id);
    cmd.Parameters.AddWithValue("@openId", openId);
    var affected = await cmd.ExecuteNonQueryAsync();
    if (affected == 0)
    {
        return Results.NotFound(new { message = "这封信已经不在了" });
    }

    return Results.Ok(new { ok = true });
});

// 点赞 / 取消点赞
app.MapPost("/api/letters/{id:long}/like", async (Database db, HttpContext ctx, long id) =>
{
    if (!TryOpenId(ctx, out var openId))
    {
        return Results.Json(new { message = "请从微信小程序内访问" }, statusCode: 401);
    }

    await using var conn = await db.OpenAsync();

    // 只有仍然公开的信件才能点赞，避免给已隐藏/已撤回的信刷赞
    await using (var exists = conn.CreateCommand())
    {
        exists.CommandText = "SELECT 1 FROM letters WHERE id = @id AND status = 1 AND is_public = 1";
        exists.Parameters.AddWithValue("@id", id);
        if (await exists.ExecuteScalarAsync() is null)
        {
            return Results.NotFound(new { message = "这封信已经不在了" });
        }
    }

    // 明细与计数放在同一事务里，避免中途失败导致 like_count 与明细不一致
    await using var tx = await conn.BeginTransactionAsync();

    await using var insert = conn.CreateCommand();
    insert.Transaction = tx;
    insert.CommandText = "INSERT IGNORE INTO letter_likes (letter_id, open_id) VALUES (@id, @openId)";
    insert.Parameters.AddWithValue("@id", id);
    insert.Parameters.AddWithValue("@openId", openId);
    var inserted = await insert.ExecuteNonQueryAsync();

    var liked = inserted > 0;
    await using var counter = conn.CreateCommand();
    counter.Transaction = tx;
    counter.CommandText = liked
        ? "UPDATE letters SET like_count = like_count + 1 WHERE id = @id"
        : "UPDATE letters SET like_count = GREATEST(like_count - 1, 0) WHERE id = @id";
    counter.Parameters.AddWithValue("@id", id);
    await counter.ExecuteNonQueryAsync();

    await tx.CommitAsync();

    await using var query = conn.CreateCommand();
    query.CommandText = "SELECT like_count FROM letters WHERE id = @id";
    query.Parameters.AddWithValue("@id", id);
    var likeCount = Convert.ToInt32(await query.ExecuteScalarAsync() ?? 0);

    return Results.Ok(new { liked, likeCount });
});

// 回信
app.MapPost("/api/letters/{id:long}/replies", async (Database db, ContentGuard guard, HttpContext ctx, long id, ReplyRequest request) =>
{
    var content = (request.Content ?? string.Empty).Trim();
    if (content.Length < 1 || content.Length > 200)
    {
        return Results.BadRequest(new { message = "回信内容需在 1 到 200 字之间" });
    }

    if (!TryOpenId(ctx, out var openId))
    {
        return Results.Json(new { message = "请从微信小程序内访问" }, statusCode: 401);
    }

    var rejected = await guard.CheckAsync(content, openId);
    if (rejected is not null)
    {
        return Results.BadRequest(new { message = rejected });
    }

    await using var conn = await db.OpenAsync();
    await using var insert = conn.CreateCommand();
    insert.CommandText = """
        INSERT INTO letter_replies (letter_id, open_id, nickname, content, created_at)
        SELECT @id, @openId, @nickname, @content, @createdAt FROM letters WHERE id = @id AND status = 1 AND is_public = 1
        """;
    insert.Parameters.AddWithValue("@id", id);
    insert.Parameters.AddWithValue("@openId", openId);
    insert.Parameters.AddWithValue("@nickname", ContentGuard.NewNickname());
    insert.Parameters.AddWithValue("@content", content);
    insert.Parameters.AddWithValue("@createdAt", DateTime.UtcNow);
    var affected = await insert.ExecuteNonQueryAsync();
    if (affected == 0)
    {
        return Results.NotFound(new { message = "这封信已经不在了" });
    }

    await using var counter = conn.CreateCommand();
    counter.CommandText = "UPDATE letters SET reply_count = reply_count + 1 WHERE id = @id";
    counter.Parameters.AddWithValue("@id", id);
    await counter.ExecuteNonQueryAsync();

    await using var idQuery = conn.CreateCommand();
    idQuery.CommandText = "SELECT LAST_INSERT_ID()";
    var replyId = Convert.ToInt64(await idQuery.ExecuteScalarAsync());

    return Results.Ok(new { id = replyId });
});

// 举报
app.MapPost("/api/letters/{id:long}/report", async (Database db, HttpContext ctx, long id, ReportRequest request) =>
{
    var reason = (request.Reason ?? "其他").Trim();
    if (reason.Length > 100)
    {
        reason = reason[..100];
    }

    if (!TryOpenId(ctx, out var openId))
    {
        return Results.Json(new { message = "请从微信小程序内访问" }, statusCode: 401);
    }

    await using var conn = await db.OpenAsync();
    await using var cmd = conn.CreateCommand();
    cmd.CommandText = """
        INSERT INTO letter_reports (letter_id, open_id, reason)
        VALUES (@id, @openId, @reason)
        """;
    cmd.Parameters.AddWithValue("@id", id);
    cmd.Parameters.AddWithValue("@openId", openId);
    cmd.Parameters.AddWithValue("@reason", reason);
    await cmd.ExecuteNonQueryAsync();

    return Results.Ok(new { reported = true });
});

app.Run();

/// <summary>取微信下发的 openid；只有开发环境才允许回退到固定的本地 openid。</summary>
static bool TryOpenId(HttpContext ctx, out string openId)
{
    var header = ctx.Request.Headers["X-WX-OPENID"].FirstOrDefault();
    if (!string.IsNullOrWhiteSpace(header))
    {
        openId = header;
        return true;
    }

    // 公网环境拿不到 openid 就必须拒绝，否则任何人都能匿名写数据
    if (IsDevelopment())
    {
        openId = "local-dev-openid";
        return true;
    }

    openId = string.Empty;
    return false;
}

static bool IsDevelopment() =>
    string.Equals(Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT"), "Development",
        StringComparison.OrdinalIgnoreCase);

static string? NormalizeMood(string? mood)
{
    if (string.IsNullOrWhiteSpace(mood) || mood == "all")
    {
        return null;
    }

    var value = mood.Trim().ToLowerInvariant();
    return value is "warm" or "lonely" or "hopeful" or "tired" or "calm" ? value : null;
}

static LetterDto ReadLetter(MySqlDataReader reader) => new(
    reader.GetInt64("id"),
    reader.GetString("nickname"),
    reader.GetString("content"),
    reader.GetString("mood"),
    reader.GetInt32("like_count"),
    reader.GetInt32("reply_count"),
    reader.GetInt64("liked") == 1,
    // MySQL 的 DATETIME 是裸时间，显式标记为 UTC 让 JSON 输出带 Z，前端才能正确换算
    DateTime.SpecifyKind(reader.GetDateTime("created_at"), DateTimeKind.Utc),
    reader.GetInt32("status"),
    // 还没有任何回信时子查询返回 NULL
    reader.IsDBNull(reader.GetOrdinal("last_reply_at"))
        ? null
        : DateTime.SpecifyKind(reader.GetDateTime("last_reply_at"), DateTimeKind.Utc));

internal sealed record LetterDto(
    long Id,
    string Nickname,
    string Content,
    string Mood,
    int LikeCount,
    int ReplyCount,
    bool Liked,
    DateTime CreatedAt,
    int Status,
    DateTime? LastReplyAt);

internal sealed record ReplyDto(long Id, string Nickname, string Content, DateTime CreatedAt);

internal sealed record CreateLetterRequest(string? Content, string? Mood, bool IsPublic);

internal sealed record ReplyRequest(string? Content);

internal sealed record ReportRequest(string? Reason);
