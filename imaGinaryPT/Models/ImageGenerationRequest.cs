using System.Text.Json.Serialization;

namespace imaGinaryPT.Models
{
    /// <summary>
    /// 文生图请求参数模型，对应 /v1/images/generations 接口
    /// </summary>
    public class ImageGenerationRequest
    {
        /// <summary>
        /// 模型名称，固定为 gpt-image-2
        /// </summary>
        [JsonPropertyName("model")]
        public string Model { get; set; } = "gpt-image-2";

        /// <summary>
        /// 图片描述提示词
        /// </summary>
        [JsonPropertyName("prompt")]
        public string Prompt { get; set; } = string.Empty;

        /// <summary>
        /// 返回图片数量，目前仅支持 1
        /// </summary>
        [JsonPropertyName("n")]
        public int N { get; set; } = 1;

        /// <summary>
        /// 图片尺寸，支持 auto / 1024x1024 / 1536x1024 / 1024x1536 / 1536x864 / 3840x2160
        /// </summary>
        [JsonPropertyName("size")]
        public string Size { get; set; } = ImageSize.Square1024;

        /// <summary>
        /// 图片质量：low / medium / high / auto
        /// </summary>
        [JsonPropertyName("quality")]
        public string Quality { get; set; } = ImageQuality.High;

        /// <summary>
        /// 响应格式：url / b64_json
        /// </summary>
        [JsonPropertyName("response_format")]
        public string ResponseFormat { get; set; } = ImageResponseFormat.Url;

        /// <summary>
        /// 输出格式：png / jpeg（不建议 webp）
        /// </summary>
        [JsonPropertyName("output_format")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? OutputFormat { get; set; } = "png";

        /// <summary>
        /// JPEG 压缩质量（0-100），仅在 output_format 为 jpeg 时使用
        /// </summary>
        [JsonPropertyName("output_compression")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? OutputCompression { get; set; }

        /// <summary>
        /// 背景：建议默认值或 opaque，不支持 transparent
        /// </summary>
        [JsonPropertyName("background")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Background { get; set; }

        /// <summary>
        /// 安全审核：auto / low
        /// </summary>
        [JsonPropertyName("moderation")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Moderation { get; set; }

        /// <summary>
        /// 可选的用户标识，用于标记终端用户或业务来源
        /// </summary>
        [JsonPropertyName("user")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? User { get; set; }
    }

    /// <summary>
    /// 图片尺寸常量与预设
    /// </summary>
    public static class ImageSize
    {
        public const string Auto = "auto";
        public const string Square1024 = "1024x1024";
        public const string Landscape1536x1024 = "1536x1024";
        public const string Portrait1024x1536 = "1024x1536";
        public const string Square2048 = "2048x2048";
        public const string Landscape2048x1152 = "2048x1152";
        public const string UltraHD3840x2160 = "3840x2160";
        public const string UltraHDPortrait2160x3840 = "2160x3840";
        public const string Custom = "自定义";

        /// <summary>
        /// 所有预设尺寸值（用于 API 传参）
        /// </summary>
        public static readonly string[] AllSizes =
        [
            Auto,
            Square1024,
            Landscape1536x1024,
            Portrait1024x1536,
            Square2048,
            Landscape2048x1152,
            UltraHD3840x2160,
            UltraHDPortrait2160x3840,
            Custom
        ];

        /// <summary>
        /// 带说明的显示标签（与 AllSizes 索引一一对应）
        /// </summary>
        public static readonly string[] DisplayLabels =
        [
            "auto（自动）",
            "1024×1024（正方形）",
            "1536×1024（横向）",
            "1024×1536（纵向）",
            "2048×2048（2K 正方形）",
            "2048×1152（2K 横向）",
            "3840×2160（4K 横向）",
            "2160×3840（4K 纵向）",
            "✏️ 自定义尺寸"
        ];
    }

    /// <summary>
    /// 尺寸校验器，根据 API 限制自动调整自定义尺寸
    /// 限制规则：
    ///   - 最大边长 ≤ 3840
    ///   - 宽高均为 16 的倍数
    ///   - 长边:短边 ≤ 3:1
    ///   - 总像素 ≥ 655,360 且 ≤ 8,294,400
    /// </summary>
    public static class SizeValidator
    {
        public const int MaxEdge = 3840;
        public const int MultipleOf = 16;
        public const double MaxRatio = 3.0;
        public const int MinPixels = 655_360;
        public const int MaxPixels = 8_294_400;

        /// <summary>
        /// 验证并自动校正尺寸，返回合规的 "WxH" 字符串。
        /// 如果无法校正则返回错误信息。
        /// </summary>
        public static (bool IsValid, string Result, string? Error) ValidateAndCorrect(int width, int height)
        {
            if (width <= 0 || height <= 0)
                return (false, "", "宽度和高度必须为正整数");

            // 1. 对齐到 16 的倍数
            width = RoundToMultiple(width);
            height = RoundToMultiple(height);

            // 2. 限制最大边长
            if (width > MaxEdge) width = MaxEdge;
            if (height > MaxEdge) height = MaxEdge;

            // 再次对齐（限制后可能不是 16 的倍数）
            width = RoundToMultiple(width);
            height = RoundToMultiple(height);

            // 3. 检查比例并调整
            double ratio = (double)Math.Max(width, height) / Math.Min(width, height);
            if (ratio > MaxRatio)
            {
                // 增大短边使比例达标
                int longEdge = Math.Max(width, height);
                int minShort = RoundToMultiple((int)Math.Ceiling(longEdge / MaxRatio));
                if (width < height)
                    width = Math.Max(width, minShort);
                else
                    height = Math.Max(height, minShort);
            }

            // 4. 检查像素范围
            long pixels = (long)width * height;
            if (pixels < MinPixels)
            {
                // 等比放大到最小像素
                double scale = Math.Sqrt((double)MinPixels / pixels);
                width = RoundToMultiple((int)Math.Ceiling(width * scale));
                height = RoundToMultiple((int)Math.Ceiling(height * scale));
            }

            pixels = (long)width * height;
            if (pixels > MaxPixels)
            {
                // 等比缩小到最大像素
                double scale = Math.Sqrt((double)MaxPixels / pixels);
                width = RoundToMultiple((int)Math.Floor(width * scale));
                height = RoundToMultiple((int)Math.Floor(height * scale));
            }

            // 最终安全检查
            width = Math.Clamp(RoundToMultiple(width), MultipleOf, MaxEdge);
            height = Math.Clamp(RoundToMultiple(height), MultipleOf, MaxEdge);

            return (true, $"{width}x{height}", null);
        }

        /// <summary>
        /// 解析 "WxH" 格式字符串
        /// </summary>
        public static bool TryParse(string sizeStr, out int width, out int height)
        {
            width = 0;
            height = 0;
            if (string.IsNullOrWhiteSpace(sizeStr)) return false;

            var parts = sizeStr.Split('x', 'X', '×');
            if (parts.Length != 2) return false;

            return int.TryParse(parts[0].Trim(), out width) &&
                   int.TryParse(parts[1].Trim(), out height);
        }

        private static int RoundToMultiple(int value)
        {
            int remainder = value % MultipleOf;
            if (remainder == 0) return value;
            return value + (MultipleOf - remainder); // 向上取整
        }
    }

    /// <summary>
    /// 图片质量常量
    /// </summary>
    public static class ImageQuality
    {
        public const string Auto = "auto";
        public const string Low = "low";
        public const string Medium = "medium";
        public const string High = "high";

        public static readonly string[] AllQualities = [Auto, Low, Medium, High];
    }

    /// <summary>
    /// 响应格式常量
    /// </summary>
    public static class ImageResponseFormat
    {
        public const string Url = "url";
        public const string Base64Json = "b64_json";
    }
}
