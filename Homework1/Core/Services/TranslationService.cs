using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Homework1.Core.Services
{
    public class TranslationService : ITranslationService
    {
        private readonly HttpClient _httpClient;
        private const string ApiUrl = "https://api.mymemory.translated.net/get";
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> Cache = new();

        public TranslationService(HttpClient httpClient)
        {
            _httpClient = httpClient;
            if (!_httpClient.DefaultRequestHeaders.Contains("User-Agent"))
            {
                _httpClient.DefaultRequestHeaders.Add("User-Agent", "AbioticBot/1.0 (contact@example.com)");
            }
        }

        public async Task<string> TranslateAsync(string text, string fromLanguage, string toLanguage, CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(text)) return text;

            // Check cache first
            var cacheKey = $"{fromLanguage}|{toLanguage}|{text}";
            if (Cache.TryGetValue(cacheKey, out var cached)) return cached;

            try
            {
                const int maxChunkSize = 500;
                var result = new System.Text.StringBuilder();
                
                for (int i = 0; i < text.Length; i += maxChunkSize)
                {
                    var chunkSize = Math.Min(maxChunkSize, text.Length - i);
                    var chunk = text.Substring(i, chunkSize);
                    
                    var chunkCacheKey = $"{fromLanguage}|{toLanguage}|{chunk}";
                    if (Cache.TryGetValue(chunkCacheKey, out var cachedChunk))
                    {
                        result.Append(cachedChunk);
                        continue;
                    }

                    var url = $"{ApiUrl}?q={Uri.EscapeDataString(chunk)}&langpair={fromLanguage}|{toLanguage}";
                    
                    try 
                    {
                        var response = await _httpClient.GetAsync(url, ct);
                        
                        if (response.StatusCode == (HttpStatusCode)429)
                        {
                            Console.WriteLine("[TranslationService] Error 429: Too many requests. Skipping remaining chunks.");
                            return text;
                        }

                        response.EnsureSuccessStatusCode();
                        
                        var jsonString = await response.Content.ReadAsStringAsync(ct);
                        var json = JsonDocument.Parse(jsonString);

                        if (json.RootElement.TryGetProperty("responseData", out var responseData))
                        {
                            var translatedChunk = responseData.GetProperty("translatedText").GetString();
                            if (!string.IsNullOrEmpty(translatedChunk))
                            {
                                var decoded = WebUtility.HtmlDecode(translatedChunk);
                                result.Append(decoded);
                                Cache.TryAdd(chunkCacheKey, decoded);
                            }
                            else
                            {
                                result.Append(chunk);
                            }
                        }
                    }
                    catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.TooManyRequests)
                    {
                        Console.WriteLine("[TranslationService] Rate limit hit (429).");
                        return text;
                    }
                    
                    await Task.Delay(500, ct);
                }

                var finalResult = result.ToString();
                Cache.TryAdd(cacheKey, finalResult);
                return finalResult;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[TranslationService] Error: {ex.Message}");
            }

            return text;
        }
    }
}
