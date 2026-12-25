using MySqlConnector;

namespace YuetuApi;

public sealed class Database
{
    private readonly string _connectionString;
    private readonly string _serverConnectionString;
    private readonly string _databaseName;

    public Database(IConfiguration config)
    {
        var address = Env("MYSQL_ADDRESS") ?? config["Mysql:Address"] ?? "127.0.0.1:3306";
        var parts = address.Split(':', 2);
        _databaseName = Env("MYSQL_DATABASE") ?? config["Mysql:Database"] ?? "yuetu";

        var builder = new MySqlConnectionStringBuilder
        {
            Server = parts[0],
            Port = parts.Length > 1 ? uint.Parse(parts[1]) : 3306,
            UserID = Env("MYSQL_USERNAME") ?? config["Mysql:Username"] ?? "root",
            Password = Env("MYSQL_PASSWORD") ?? config["Mysql:Password"] ?? string.Empty,
            CharacterSet = "utf8mb4",
            ConnectionTimeout = 10,
            Pooling = true,
            // 云托管 MySQL 在内网直连，TLS 协商会失败，显式关闭 SSL
            SslMode = MySqlSslMode.None
        };

        _serverConnectionString = builder.ConnectionString;
        builder.Database = _databaseName;
        _connectionString = builder.ConnectionString;
    }

    private static string? Env(string name)
    {
        var value = Environment.GetEnvironmentVariable(name);
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }

    public async Task<MySqlConnection> OpenAsync(CancellationToken ct = default)
    {
        var connection = new MySqlConnection(_connectionString);
        await connection.OpenAsync(ct);
        return connection;
    }

    public async Task EnsureSchemaAsync(CancellationToken ct = default)
    {
        await using (var server = new MySqlConnection(_serverConnectionString))
        {
            await server.OpenAsync(ct);
            await using var createDb = server.CreateCommand();
            createDb.CommandText =
                $"CREATE DATABASE IF NOT EXISTS `{_databaseName}` DEFAULT CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci";
            await createDb.ExecuteNonQueryAsync(ct);
        }

        await using var connection = await OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = Schema;
        await command.ExecuteNonQueryAsync(ct);

        // 老库升级：手记默认私密，旧数据是否公开由 is_public 决定
        try
        {
            await using var alter = connection.CreateCommand();
            alter.CommandText = "ALTER TABLE letters ADD COLUMN is_public TINYINT NOT NULL DEFAULT 0 COMMENT '0=仅自己可见 1=公开'";
            await alter.ExecuteNonQueryAsync(ct);
        }
        catch (MySqlException ex) when (ex.Number == 1060)
        {
            // 已存在该列，忽略
        }
    }

    private const string Schema = """
        CREATE TABLE IF NOT EXISTS letters (
          id BIGINT UNSIGNED NOT NULL AUTO_INCREMENT,
          open_id VARCHAR(64) NOT NULL,
          nickname VARCHAR(32) NOT NULL,
          content TEXT NOT NULL,
          mood VARCHAR(16) NOT NULL DEFAULT 'calm',
          like_count INT NOT NULL DEFAULT 0,
          reply_count INT NOT NULL DEFAULT 0,
          status TINYINT NOT NULL DEFAULT 1 COMMENT '1=正常 0=隐藏 2=作者撤回',
          created_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
          PRIMARY KEY (id),
          KEY idx_letters_created (created_at),
          KEY idx_letters_mood (mood)
        ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

        CREATE TABLE IF NOT EXISTS letter_replies (
          id BIGINT UNSIGNED NOT NULL AUTO_INCREMENT,
          letter_id BIGINT UNSIGNED NOT NULL,
          open_id VARCHAR(64) NOT NULL,
          nickname VARCHAR(32) NOT NULL,
          content VARCHAR(500) NOT NULL,
          status TINYINT NOT NULL DEFAULT 1,
          created_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
          PRIMARY KEY (id),
          KEY idx_replies_letter (letter_id)
        ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

        CREATE TABLE IF NOT EXISTS letter_likes (
          letter_id BIGINT UNSIGNED NOT NULL,
          open_id VARCHAR(64) NOT NULL,
          created_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
          PRIMARY KEY (letter_id, open_id)
        ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;

        CREATE TABLE IF NOT EXISTS letter_reports (
          id BIGINT UNSIGNED NOT NULL AUTO_INCREMENT,
          letter_id BIGINT UNSIGNED NOT NULL,
          open_id VARCHAR(64) NOT NULL,
          reason VARCHAR(100) NOT NULL DEFAULT '',
          created_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
          PRIMARY KEY (id),
          KEY idx_reports_letter (letter_id)
        ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci;
        """;
}
