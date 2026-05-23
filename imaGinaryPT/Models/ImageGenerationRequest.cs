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
        public string Size { get; set; } = ImageSize.K1_1x1;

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

        // 1K
        public const string K1_1x1 = "1024x1024";
        public const string K1_3x4 = "768x1024";
        public const string K1_4x3 = "1024x768";
        public const string K1_16x9 = "1024x576";
        public const string K1_9x16 = "576x1024";

        // 2K
        public const string K2_1x1 = "2048x2048";
        public const string K2_3x4 = "1536x2048";
        public const string K2_4x3 = "2048x1536";
        public const string K2_16x9 = "2048x1152";
        public const string K2_9x16 = "1152x2048";

        // 4K
        public const string K4_1x1 = "2880x2880";
        public const string K4_3x4 = "2160x2880";
        public const string K4_4x3 = "3840x2880";
        public const string K4_16x9 = "3840x2160";
        public const string K4_9x16 = "2160x3840";

        public const string Custom = "自定义";

        public static readonly string[] AllSizes =
        [
            Auto,
            K1_1x1, K1_3x4, K1_4x3, K1_16x9, K1_9x16,
            K2_1x1, K2_3x4, K2_4x3, K2_16x9, K2_9x16,
            K4_1x1, K4_3x4, K4_4x3, K4_16x9, K4_9x16,
            Custom
        ];

        public static readonly string[] DisplayLabels =
        [
            "auto（自动）",
            "1K 1:1  1024×1024",
            "1K 3:4  768×1024",
            "1K 4:3  1024×768",
            "1K 16:9  1024×576",
            "1K 9:16  576×1024",
            "2K 1:1  2048×2048",
            "2K 3:4  1536×2048",
            "2K 4:3  2048×1536",
            "2K 16:9  2048×1152",
            "2K 9:16  1152×2048",
            "4K 1:1  2880×2880",
            "4K 3:4  2160×2880",
            "4K 4:3  3840×2880",
            "4K 16:9  3840×2160",
            "4K 9:16  2160×3840",
            "✏️ 自定义尺寸"
        ];

        public static readonly string[] GroupLabels = ["auto", "1K", "2K", "4K", "自定义"];
        public static readonly string[] RatioLabels = ["1:1", "3:4", "4:3", "16:9", "9:16"];

        private static readonly string[,] SizeTable =
        {
            { K1_1x1, K1_3x4, K1_4x3, K1_16x9, K1_9x16 },
            { K2_1x1, K2_3x4, K2_4x3, K2_16x9, K2_9x16 },
            { K4_1x1, K4_3x4, K4_4x3, K4_16x9, K4_9x16 },
        };

        public static string GetSize(int group, int ratio)
        {
            if (group == 0) return Auto;
            if (group == 4) return Custom;
            if (group >= 1 && group <= 3 && ratio >= 0 && ratio <= 4)
                return SizeTable[group - 1, ratio];
            return Auto;
        }

        public static bool ParseGroupAndRatio(string size, out int group, out int ratio)
        {
            group = 0; ratio = 0;
            if (string.IsNullOrEmpty(size) || size == Auto) return true;
            if (size == Custom) { group = 4; return true; }
            for (int g = 0; g < 3; g++)
                for (int r = 0; r < 5; r++)
                    if (SizeTable[g, r] == size)
                    { group = g + 1; ratio = r; return true; }
            return false;
        }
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
