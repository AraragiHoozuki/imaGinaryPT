using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using imaGinaryPT.Models;

namespace imaGinaryPT.Services
{
    /// <summary>
    /// GPT Image 2 API 服务实现，负责文生图与图片编辑请求的发送与响应解析
    /// </summary>
    public class ImageGenerationService : IImageGenerationService, IDisposable
    {
        // ── 常量 ──────────────────────────────────────────────────────────────

        private const string DefaultBaseUrl = "https://api.openai.com";
        private const string GenerationsEndpoint = "/v1/images/generations";
        private const string EditsEndpoint = "/v1/images/edits";
        private static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(600);

        // ── JSON 序列化选项 ───────────────────────────────────────────────────

        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
            DefaultIgnoreCondition =
                System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
            WriteIndented = false
        };

        // ── 内部状态 ──────────────────────────────────────────────────────────

        private HttpClient _httpClient;
        private string _apiKey = string.Empty;
        private string _baseUrl = DefaultBaseUrl;
        private int _timeoutSeconds = 600;
        private bool _disposed;

        // ── 构造函数 ──────────────────────────────────────────────────────────

        public ImageGenerationService()
        {
            _httpClient = BuildHttpClient();
        }

        /// <summary>
        /// 供依赖注入使用的构造函数（注入 IHttpClientFactory 更佳，此处保持简洁）
        /// </summary>
        public ImageGenerationService(string apiKey, string baseUrl = DefaultBaseUrl)
        {
            _apiKey = apiKey;
            _baseUrl = NormalizeBaseUrl(baseUrl);
            _httpClient = BuildHttpClient();
        }

        // ── IImageGenerationService 实现 ──────────────────────────────────────

        /// <inheritdoc/>
        public bool IsConfigured => !string.IsNullOrWhiteSpace(_apiKey);

        /// <inheritdoc/>
        public void UpdateConfiguration(string apiKey, string baseUrl, int timeoutSeconds = 600)
        {
            _apiKey = apiKey?.Trim() ?? string.Empty;
            _baseUrl = NormalizeBaseUrl(baseUrl);
            _timeoutSeconds = timeoutSeconds > 0 ? timeoutSeconds : 600;

            // 重建 HttpClient 以使新的 BaseAddress 和超时生效
            // 注意：不销毁旧客户端，因为可能有进行中的请求正在使用它
            // 旧客户端会在不再被引用后由 GC 自动回收
            _httpClient = BuildHttpClient();
        }

        /// <inheritdoc/>
        public async Task<ImageGenerationResult> GenerateImageAsync(
            ImageGenerationRequest request,
            CancellationToken cancellationToken = default)
        {
            // ── 前置验证 ──────────────────────────────────────────────────────
            if (!IsConfigured)
                return ImageGenerationResult.Failure("API Key 未配置，请先在设置中填写 API Key。");

            if (string.IsNullOrWhiteSpace(request.Prompt))
                return ImageGenerationResult.Failure("提示词（Prompt）不能为空。");

            // 捕获当前配置的本地引用，防止请求期间切换 Profile 导致中断
            var client = _httpClient;
            var apiKey = _apiKey;
            var timeout = _timeoutSeconds;

            // ── 构建请求体 ────────────────────────────────────────────────────
            string requestJson;
            try
            {
                requestJson = JsonSerializer.Serialize(request, JsonOptions);
            }
            catch (Exception ex)
            {
                return ImageGenerationResult.Failure($"请求序列化失败：{ex.Message}", ex);
            }

            using var content = new StringContent(requestJson, Encoding.UTF8, "application/json");

            // ── 构建 HTTP 请求 ────────────────────────────────────────────────
            using var httpRequest = new HttpRequestMessage(HttpMethod.Post, GenerationsEndpoint)
            {
                Content = content
            };
            httpRequest.Headers.Authorization =
                new AuthenticationHeaderValue("Bearer", apiKey);
            httpRequest.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("*/*"));

            // ── 发送请求 ──────────────────────────────────────────────────────
            HttpResponseMessage httpResponse;
            try
            {
                httpResponse = await client
                    .SendAsync(httpRequest, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return ImageGenerationResult.Failure("请求已被用户取消。");
            }
            catch (TaskCanceledException)
            {
                return ImageGenerationResult.Failure(
                    $"请求超时（超过 {timeout} 秒），请检查网络连接或在 Profile 中调整超时时间。");
            }
            catch (HttpRequestException ex)
            {
                return ImageGenerationResult.Failure($"网络请求失败：{ex.Message}", ex);
            }

            // ── 读取并解析响应 ────────────────────────────────────────────────
            using (httpResponse)
            {
                return await ParseResponseAsync(httpResponse, cancellationToken)
                    .ConfigureAwait(false);
            }
        }

        /// <inheritdoc/>
        public async Task<ImageGenerationResult> EditImageAsync(
            ImageEditRequest request,
            CancellationToken cancellationToken = default)
        {
            // ── 前置验证 ──────────────────────────────────────────────────────
            if (!IsConfigured)
                return ImageGenerationResult.Failure("API Key 未配置，请先在设置中填写 API Key。");

            if (string.IsNullOrWhiteSpace(request.Prompt))
                return ImageGenerationResult.Failure("编辑提示词（Prompt）不能为空。");

            if (!request.HasImage)
                return ImageGenerationResult.Failure("必须提供要编辑的图片（文件路径或数据流）。");

            // 捕获当前配置的本地引用，防止请求期间切换 Profile 导致中断
            var client = _httpClient;
            var apiKey = _apiKey;
            var timeout = _timeoutSeconds;

            // ── 构建 multipart/form-data 内容 ─────────────────────────────────
            MultipartFormDataContent formContent;
            try
            {
                formContent = await BuildMultipartContentAsync(request, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (FileNotFoundException ex)
            {
                return ImageGenerationResult.Failure($"图片文件未找到：{ex.FileName}", ex);
            }
            catch (Exception ex)
            {
                return ImageGenerationResult.Failure($"构建请求内容失败：{ex.Message}", ex);
            }

            // ── 构建 HTTP 请求 ────────────────────────────────────────────────
            using (formContent)
            using (var httpRequest = new HttpRequestMessage(HttpMethod.Post, EditsEndpoint)
            {
                Content = formContent
            })
            {
                httpRequest.Headers.Authorization =
                    new AuthenticationHeaderValue("Bearer", apiKey);
                httpRequest.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("*/*"));

                // ── 发送请求 ──────────────────────────────────────────────────
                HttpResponseMessage httpResponse;
                try
                {
                    httpResponse = await client
                        .SendAsync(httpRequest, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                        .ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    return ImageGenerationResult.Failure("请求已被用户取消。");
                }
                catch (TaskCanceledException)
                {
                    return ImageGenerationResult.Failure(
                        $"请求超时（超过 {timeout} 秒），图片编辑可能需要更长时间，请在 Profile 中调整超时时间。");
                }
                catch (HttpRequestException ex)
                {
                    return ImageGenerationResult.Failure($"网络请求失败：{ex.Message}", ex);
                }

                // ── 读取并解析响应 ────────────────────────────────────────────
                using (httpResponse)
                {
                    return await ParseResponseAsync(httpResponse, cancellationToken)
                        .ConfigureAwait(false);
                }
            }
        }

        // ── 私有辅助方法 ──────────────────────────────────────────────────────

        /// <summary>
        /// 解析 HTTP 响应，区分成功与错误场景
        /// </summary>
        private static async Task<ImageGenerationResult> ParseResponseAsync(
            HttpResponseMessage httpResponse,
            CancellationToken cancellationToken)
        {
            string responseBody;
            try
            {
                responseBody = await httpResponse.Content
                    .ReadAsStringAsync(cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                return ImageGenerationResult.Failure($"读取响应内容失败：{ex.Message}", ex);
            }

            // 成功响应 200
            if (httpResponse.IsSuccessStatusCode)
            {
                try
                {
                    var response = JsonSerializer.Deserialize<ImageGenerationResponse>(
                        responseBody, JsonOptions);

                    if (response is null)
                        return ImageGenerationResult.Failure("响应内容解析为空，请检查 API 返回格式。");

                    if (response.Data is null || response.Data.Count == 0)
                        return ImageGenerationResult.Failure("API 返回成功，但未包含任何图片数据。");

                    return ImageGenerationResult.Success(response);
                }
                catch (JsonException ex)
                {
                    return ImageGenerationResult.Failure(
                        $"响应 JSON 解析失败：{ex.Message}\n原始内容：{Truncate(responseBody, 300)}", ex);
                }
            }

            // 错误响应，尝试解析错误详情
            string errorMessage = BuildErrorMessage(httpResponse.StatusCode, responseBody);
            return ImageGenerationResult.Failure(errorMessage);
        }

        /// <summary>
        /// 根据 HTTP 状态码和响应体构造用户友好的错误信息
        /// </summary>
        private static string BuildErrorMessage(HttpStatusCode statusCode, string responseBody)
        {
            // 尝试解析 API 错误体
            string? apiErrorDetail = null;
            try
            {
                var apiError = JsonSerializer.Deserialize<ImageApiError>(responseBody, JsonOptions);
                if (apiError?.Error?.Message is { } msg)
                    apiErrorDetail = msg;
            }
            catch
            {
                // 忽略解析错误，回退到原始内容
            }

            string baseMessage = statusCode switch
            {
                HttpStatusCode.Unauthorized => "API Key 无效或已过期（401 Unauthorized）",
                HttpStatusCode.Forbidden => "无权限访问此接口（403 Forbidden）",
                HttpStatusCode.TooManyRequests => "请求频率超限，请稍后重试（429 Too Many Requests）",
                HttpStatusCode.InternalServerError => "服务器内部错误，请稍后重试（500）",
                HttpStatusCode.ServiceUnavailable => "服务暂时不可用，请稍后重试（503）",
                _ => $"请求失败，状态码：{(int)statusCode} {statusCode}"
            };

            return apiErrorDetail is not null
                ? $"{baseMessage}\n错误详情：{apiErrorDetail}"
                : $"{baseMessage}\n原始响应：{Truncate(responseBody, 300)}";
        }

        /// <summary>
        /// 构建配置好的 HttpClient，设置 BaseAddress 和超时
        /// </summary>
        private HttpClient BuildHttpClient()
        {
            var handler = new HttpClientHandler
            {
                // 跨平台保持一致的行为
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
            };

            var client = new HttpClient(handler)
            {
                BaseAddress = new Uri(_baseUrl),
                Timeout = TimeSpan.FromSeconds(_timeoutSeconds)
            };

            // 添加 User-Agent 头，防止部分 API 因缺少 UA 拒绝请求
            client.DefaultRequestHeaders.UserAgent.ParseAdd("imaGinaryPT/1.0 (MAUI)");

            return client;
        }

        /// <summary>
        /// 规范化 Base URL（去掉末尾斜杠）
        /// </summary>
        private static string NormalizeBaseUrl(string url)
        {
            if (string.IsNullOrWhiteSpace(url))
                return DefaultBaseUrl;

            return url.TrimEnd('/');
        }

        /// <summary>
        /// 截断字符串，用于日志/错误信息展示
        /// </summary>
        private static string Truncate(string text, int maxLength)
            => text.Length <= maxLength ? text : text[..maxLength] + "...";

        /// <summary>
        /// 构建图片编辑的 multipart/form-data 请求内容
        /// </summary>
        private static async Task<MultipartFormDataContent> BuildMultipartContentAsync(
            ImageEditRequest request,
            CancellationToken cancellationToken)
        {
            var form = new MultipartFormDataContent();

            // ── 必填文本字段 ──────────────────────────────────────────────────
            form.Add(new StringContent(request.Model), "model");
            form.Add(new StringContent(request.Prompt), "prompt");

            // ── 图片文件（必填） ──────────────────────────────────────────────
            if (request.ImageFilePaths is not null && request.ImageFilePaths.Count > 0)
            {
                foreach (var path in request.ImageFilePaths)
                {
                    if (!File.Exists(path))
                        throw new FileNotFoundException("图片文件不存在", path);

                    var fileBytes = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
                    var imageContent = new ByteArrayContent(fileBytes);
                    imageContent.Headers.ContentType = new MediaTypeHeaderValue(GuessMediaType(path));
                    string fileName = Path.GetFileName(path);
                    form.Add(imageContent, "image", fileName);
                }
            }
            else if (request.ImageStream is not null)
            {
                // 从 Stream 读取
                var imageContent = new StreamContent(request.ImageStream);
                imageContent.Headers.ContentType =
                    new MediaTypeHeaderValue(GuessMediaType(request.ImageFileName));
                string fileName = request.ImageFileName ?? "image.png";
                form.Add(imageContent, "image", fileName);
            }
            else if (!string.IsNullOrWhiteSpace(request.ImageFilePath))
            {
                // 从文件路径读取
                if (!File.Exists(request.ImageFilePath))
                    throw new FileNotFoundException(
                        "图片文件不存在", request.ImageFilePath);

                var fileBytes = await File.ReadAllBytesAsync(
                    request.ImageFilePath, cancellationToken).ConfigureAwait(false);
                var imageContent = new ByteArrayContent(fileBytes);
                imageContent.Headers.ContentType =
                    new MediaTypeHeaderValue(GuessMediaType(request.ImageFilePath));
                string fileName = Path.GetFileName(request.ImageFilePath);
                form.Add(imageContent, "image", fileName);
            }

            // ── Mask 文件（预留，暂不实现逻辑） ───────────────────────────────
            // TODO: 未来实现 mask 上传
            // if (request.HasMask) { ... }

            // ── 可选文本字段 ──────────────────────────────────────────────────
            form.Add(new StringContent(request.N.ToString()), "n");
            form.Add(new StringContent(request.Size), "size");
            form.Add(new StringContent(request.Quality), "quality");
            form.Add(new StringContent(request.ResponseFormat), "response_format");

            if (!string.IsNullOrWhiteSpace(request.OutputFormat))
                form.Add(new StringContent(request.OutputFormat), "output_format");

            if (request.OutputCompression.HasValue)
                form.Add(new StringContent(request.OutputCompression.Value.ToString()), "output_compression");

            if (!string.IsNullOrWhiteSpace(request.Background))
                form.Add(new StringContent(request.Background), "background");

            if (!string.IsNullOrWhiteSpace(request.Moderation))
                form.Add(new StringContent(request.Moderation), "moderation");

            if (!string.IsNullOrWhiteSpace(request.InputFidelity))
                form.Add(new StringContent(request.InputFidelity), "input_fidelity");

            if (!string.IsNullOrWhiteSpace(request.User))
                form.Add(new StringContent(request.User), "user");

            return form;
        }

        /// <summary>
        /// 根据文件名/路径猜测 MIME 类型
        /// </summary>
        private static string GuessMediaType(string? fileNameOrPath)
        {
            if (string.IsNullOrWhiteSpace(fileNameOrPath))
                return "image/png";

            string ext = Path.GetExtension(fileNameOrPath).ToLowerInvariant();
            return ext switch
            {
                ".jpg" or ".jpeg" => "image/jpeg",
                ".png" => "image/png",
                ".gif" => "image/gif",
                ".webp" => "image/webp",
                ".bmp" => "image/bmp",
                _ => "application/octet-stream"
            };
        }

        // ── IDisposable ───────────────────────────────────────────────────────

        public void Dispose()
        {
            if (_disposed) return;
            _httpClient.Dispose();
            _disposed = true;
            GC.SuppressFinalize(this);
        }
    }
}
