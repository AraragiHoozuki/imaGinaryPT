using System.Text.Json.Serialization;

namespace imaGinaryPT.Models
{
    /// <summary>
    /// API 配置文件，包含连接 GPT Image 2 所需的全部信息
    /// </summary>
    public class ApiProfile
    {
        /// <summary>
        /// 唯一标识符
        /// </summary>
        [JsonPropertyName("id")]
        public string Id { get; set; } = Guid.NewGuid().ToString("N");

        /// <summary>
        /// 配置名称（用户自定义的显示名，如 "生产环境"、"测试账号"）
        /// </summary>
        [JsonPropertyName("name")]
        public string Name { get; set; } = string.Empty;

        /// <summary>
        /// API Base URL（如 https://www.packyapi.com）
        /// </summary>
        [JsonPropertyName("api_base_url")]
        public string ApiBaseUrl { get; set; } = "https://www.packyapi.com";

        /// <summary>
        /// API Key（Bearer Token）
        /// </summary>
        [JsonPropertyName("api_key")]
        public string ApiKey { get; set; } = string.Empty;

        /// <summary>
        /// 模型名称（如 gpt-image-2）
        /// </summary>
        [JsonPropertyName("model")]
        public string Model { get; set; } = "gpt-image-2";

        /// <summary>
        /// API 格式：gpt-image / grok-imagine
        /// </summary>
        [JsonPropertyName("api_format")]
        public string ApiFormat { get; set; } = "gpt-image";

        /// <summary>
        /// 响应格式：url / b64_json
        /// </summary>
        [JsonPropertyName("response_format")]
        public string ResponseFormat { get; set; } = "url";

        /// <summary>
        /// 请求超时时间（秒），默认 600 秒
        /// </summary>
        [JsonPropertyName("timeout_seconds")]
        public int TimeoutSeconds { get; set; } = 600;

        /// <summary>
        /// 创建时间
        /// </summary>
        [JsonPropertyName("created_at")]
        public DateTime CreatedAt { get; set; } = DateTime.Now;

        /// <summary>
        /// 最后修改时间
        /// </summary>
        [JsonPropertyName("updated_at")]
        public DateTime UpdatedAt { get; set; } = DateTime.Now;

        /// <summary>
        /// 备注信息（可选）
        /// </summary>
        [JsonPropertyName("notes")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Notes { get; set; }

        /// <summary>
        /// 配置是否有效（至少有 Key 和 URL）
        /// </summary>
        [JsonIgnore]
        public bool IsValid =>
            !string.IsNullOrWhiteSpace(ApiKey) &&
            !string.IsNullOrWhiteSpace(ApiBaseUrl);

        /// <summary>
        /// 创建一个深拷贝（用于编辑时不影响原对象）
        /// </summary>
        public ApiProfile Clone() => new()
        {
            Id = Id,
            Name = Name,
            ApiBaseUrl = ApiBaseUrl,
            ApiKey = ApiKey,
            Model = Model,
            ApiFormat = ApiFormat,
            ResponseFormat = ResponseFormat,
            TimeoutSeconds = TimeoutSeconds,
            CreatedAt = CreatedAt,
            UpdatedAt = UpdatedAt,
            Notes = Notes
        };
    }

    /// <summary>
    /// 所有 Profile 的持久化存储根对象
    /// </summary>
    public class ProfileStore
    {
        /// <summary>
        /// 所有已保存的 Profile 列表
        /// </summary>
        [JsonPropertyName("profiles")]
        public List<ApiProfile> Profiles { get; set; } = [];

        /// <summary>
        /// 当前选中的 Profile ID（为 null 表示未选择）
        /// </summary>
        [JsonPropertyName("active_profile_id")]
        public string? ActiveProfileId { get; set; }
    }
}
