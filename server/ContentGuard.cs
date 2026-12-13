using System.Net.Http.Json;
using System.Text.Json;

namespace YuetuApi;

/// <summary>微信内容安全检测（msgSecCheck）与匿名花名生成。</summary>
public sealed class ContentGuard
{
    private readonly HttpClient _http;
    private readonly string? _appId;
    private readonly string? _appSecret;
    private readonly ILogger<ContentGuard> _logger;
    private string? _accessToken;
    private DateTime _tokenExpiresAt = DateTime.MinValue;

    public ContentGuard(HttpClient http, IConfiguration config, ILogger<ContentGuard> logger)
    {
        _http = http;
        _logger = logger;
        _appId = Env("WX_APPID") ?? config["WeChat:AppId"];
        _appSecret = Env("WX_APPSECRET") ?? config["WeChat:AppSecret"];
    }

    private static string? Env(string name)
    {
        var value = Environment.GetEnvironmentVariable(name);
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }

    public bool Enabled => !string.IsNullOrWhiteSpace(_appId) && !string.IsNullOrWhiteSpace(_appSecret);

    /// <summary>返回 null 表示通过，否则返回拒绝原因。</summary>
    public async Task<string?> CheckAsync(string content, string openId, CancellationToken ct = default)
    {
        if (!Enabled)
        {
            // 生产环境不允许在内容检测缺失时静默放行
            if (string.Equals(Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT"), "Production",
                    StringComparison.OrdinalIgnoreCase))
            {
                _logger.LogError("生产环境未配置 WX_APPID/WX_APPSECRET，内容安全检测不可用，已拒绝写入");
                return "内容检测暂不可用，请稍后再试";
            }

            _logger.LogWarning("未配置 WX_APPID/WX_APPSECRET，内容安全检测已跳过");
            return null;
        }

        var token = await GetAccessTokenAsync(ct);
        if (token is null)
        {
            return "内容检测服务暂不可用，请稍后再试";
        }

        var url = $"https://api.weixin.qq.com/wxa/msg_sec_check?access_token={token}";
        var payload = new
        {
            version = 2,
            openid = openId,
            scene = 2,
            content
        };

        try
        {
            using var response = await _http.PostAsJsonAsync(url, payload, ct);
            var body = await response.Content.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;

            var errcode = root.TryGetProperty("errcode", out var ec) ? ec.GetInt32() : 0;
            if (errcode != 0)
            {
                // 只记录 errcode，避免把响应体或带 access_token 的 URL 写进日志
                _logger.LogWarning("msg_sec_check 调用失败: errcode={Errcode}", errcode);
                // openid 不合法通常说明请求不是从微信小程序里发出来的
                if (errcode == 40003)
                {
                    return "请从微信小程序内访问";
                }

                return "内容检测服务暂不可用，请稍后再试";
            }

            var suggest = root.GetProperty("result").GetProperty("suggest").GetString();
            return string.Equals(suggest, "pass", StringComparison.OrdinalIgnoreCase)
                ? null
                : "这封信里有不太合适的内容，换个说法再投递吧";
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "msg_sec_check 请求异常");
            return "内容检测服务暂不可用，请稍后再试";
        }
    }

    private async Task<string?> GetAccessTokenAsync(CancellationToken ct)
    {
        if (_accessToken is not null && DateTime.UtcNow < _tokenExpiresAt)
        {
            return _accessToken;
        }

        var url = "https://api.weixin.qq.com/cgi-bin/token" +
                  $"?grant_type=client_credential&appid={_appId}&secret={_appSecret}";
        try
        {
            using var response = await _http.GetAsync(url, ct);
            var body = await response.Content.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(body);
            if (!doc.RootElement.TryGetProperty("access_token", out var tokenElement))
            {
                var errcode = doc.RootElement.TryGetProperty("errcode", out var ec) ? ec.GetInt32() : -1;
                _logger.LogWarning("获取 access_token 失败: errcode={Errcode}", errcode);
                return null;
            }

            _accessToken = tokenElement.GetString();
            _tokenExpiresAt = DateTime.UtcNow.AddSeconds(6000);
            return _accessToken;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "获取 access_token 异常");
            return null;
        }
    }

    private static readonly string[] Prefixes =
    {
        "夜航", "远山", "蒲公英", "旧铁盒", "橘子汽水", "月光", "慢行", "候鸟",
        "落日", "拾光", "荒原", "小岛", "南风", "槐树", "邮差", "雾里"
    };

    private static readonly string[] Suffixes =
    {
        "的旅人", "写信", "不说话", "在路口", "数星星", "打盹", "赶路", "听雨",
        "看云", "收信", "路过", "放空"
    };

    public static string NewNickname()
    {
        return Prefixes[Random.Shared.Next(Prefixes.Length)] + Suffixes[Random.Shared.Next(Suffixes.Length)];
    }
}
