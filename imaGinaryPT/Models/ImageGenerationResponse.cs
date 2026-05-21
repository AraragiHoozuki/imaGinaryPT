using System.Text.Json.Serialization;

namespace imaGinaryPT.Models
{
    /// <summary>
    /// 文生图 API 响应根对象
    /// </summary>
    public class ImageGenerationResponse
    {
        /// <summary>
        /// 创建时间戳（Unix 时间）
        /// </summary>
        [JsonPropertyName("created")]
        public long Created { get; set; }

        /// <summary>
        /// 返回的图片数据列表
        /// </summary>
        [JsonPropertyName("data")]
        public List<ImageData> Data { get; set; } = [];

        /// <summary>
        /// 将 Created 时间戳转换为本地 DateTime
        /// </summary>
        [JsonIgnore]
        public DateTime CreatedAt =>
            DateTimeOffset.FromUnixTimeSeconds(Created).LocalDateTime;
    }

    /// <summary>
    /// 单张图片的数据对象
    /// </summary>
    public class ImageData
    {
        /// <summary>
        /// 图片 URL（response_format 为 url 时返回）
        /// </summary>
        [JsonPropertyName("url")]
        public string? Url { get; set; }

        /// <summary>
        /// Base64 编码的图片数据（response_format 为 b64_json 时返回）
        /// </summary>
        [JsonPropertyName("b64_json")]
        public string? Base64Json { get; set; }

        /// <summary>
        /// API 修订后的提示词（可能与原始 prompt 略有不同）
        /// </summary>
        [JsonPropertyName("revised_prompt")]
        public string? RevisedPrompt { get; set; }

        /// <summary>
        /// 是否包含 URL 格式的图片数据
        /// </summary>
        [JsonIgnore]
        public bool HasUrl => !string.IsNullOrEmpty(Url);

        /// <summary>
        /// 是否包含 Base64 格式的图片数据
        /// </summary>
        [JsonIgnore]
        public bool HasBase64 => !string.IsNullOrEmpty(Base64Json);
    }

    /// <summary>
    /// API 错误响应对象
    /// </summary>
    public class ImageApiError
    {
        [JsonPropertyName("error")]
        public ErrorDetail? Error { get; set; }
    }

    /// <summary>
    /// API 错误详情
    /// </summary>
    public class ErrorDetail
    {
        [JsonPropertyName("message")]
        public string? Message { get; set; }

        [JsonPropertyName("type")]
        public string? Type { get; set; }

        [JsonPropertyName("code")]
        public string? Code { get; set; }
    }
}
