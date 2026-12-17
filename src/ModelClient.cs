using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Runtime.Versioning;

namespace Caja.Local;

public interface IReportModel
{
    bool Configured { get; }
    string Endpoint { get; }
    string Name { get; }
    void Save(string url, string model, string key);
    void Clear();
    Task<string> GenerateAsync(string instruction, string input, CancellationToken token);
}

[SupportedOSPlatform("windows")]
public sealed class ModelClient(string file) : IReportModel
{
    record Profile(string Url, string Name, string Token);
    Profile? settings = Read(file);
    static Profile? Read(string file)
    {
        if (!File.Exists(file)) return null;
        try { return JsonSerializer.Deserialize<Profile>(ProtectedData.Unprotect(File.ReadAllBytes(file), null, DataProtectionScope.CurrentUser)); }
        catch (Exception e) when (e is CryptographicException or JsonException or IOException) { return null; }
    }
    public bool Configured => settings != null;
    public string Endpoint => settings?.Url ?? "";
    public string Name => settings?.Name ?? "";
    public void Clear() { File.Delete(file); settings = null; }
    public void Save(string url, string model, string key)
    {
        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri) || (!uri.IsLoopback && uri.Scheme != "https")
           || (uri.Scheme != "http" && uri.Scheme != "https") || uri.UserInfo != "" || uri.Query != "" || uri.Fragment != "")
            throw new ArgumentException("请输入 HTTPS 地址。本机服务可填写 http://127.0.0.1，地址不能包含密钥。");
        ArgumentException.ThrowIfNullOrWhiteSpace(model);
        var data = new Profile(uri.AbsoluteUri.TrimEnd('/'), model.Trim(), key.Trim());
        File.WriteAllBytes(file + ".new", ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(data), null, DataProtectionScope.CurrentUser));
        File.Move(file + ".new", file, true);
        settings = data;
    }
    public async Task<string> GenerateAsync(string instruction, string input, CancellationToken token)
    {
        var data = settings ?? throw new InvalidOperationException("请先配置模型。");
        using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false, UseProxy = !new Uri(data.Url).IsLoopback }) { Timeout = TimeSpan.FromSeconds(120), MaxResponseContentBufferSize = 4 * 1024 * 1024 };
        if (data.Token.Length != 0) http.DefaultRequestHeaders.Authorization = new("Bearer", data.Token);
        string url = data.Url.EndsWith("/chat/completions") ? data.Url : data.Url + "/chat/completions";
        using var response = await http.PostAsJsonAsync(url, new { model = data.Name, messages = new[] { new { role = "system", content = instruction }, new { role = "user", content = input } } }, token);
        if (!response.IsSuccessStatusCode) throw new InvalidOperationException($"模型返回 {(int)response.StatusCode}，请检查配置。");
        using var payload = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token));
        var result = payload.RootElement.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString();
        if (string.IsNullOrWhiteSpace(result)) throw new InvalidDataException("模型未返回内容。");
        return result;
    }
}
