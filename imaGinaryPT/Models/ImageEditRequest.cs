namespace imaGinaryPT.Models
{
    /// <summary>
    /// 图片编辑请求参数模型，对应 /v1/images/edits 接口。
    /// 该接口使用 multipart/form-data 上传，不使用 JSON 序列化。
    /// </summary>
    public class ImageEditRequest
    {
        /// <summary>
        /// 模型名称，固定为 gpt-image-2
        /// </summary>
        public string Model { get; set; } = "gpt-image-2";

        /// <summary>
        /// 编辑指令提示词，写清楚要保留什么、修改什么、最终希望得到什么
        /// </summary>
        public string Prompt { get; set; } = string.Empty;

        /// <summary>
        /// 要编辑的图片文件路径列表（支持多张图片）
        /// </summary>
        public List<string> ImageFilePaths { get; set; } = new();

        /// <summary>
        /// 要编辑的图片文件路径（单个图片，为保持兼容保留）
        /// </summary>
        public string ImageFilePath { get; set; } = string.Empty;

        /// <summary>
        /// 要编辑的图片二进制流（与 ImageFilePath 二选一）。
        /// 当从平台文件选择器获取 Stream 时使用此属性。
        /// </summary>
        public Stream? ImageStream { get; set; }

        /// <summary>
        /// 图片文件名（当使用 ImageStream 时需要提供，用于 multipart 的文件名）
        /// </summary>
        public string? ImageFileName { get; set; }

        /// <summary>
        /// Mask 图片文件路径（可选，局部修改时使用 PNG mask）。
        /// 预留接口，暂不实现。
        /// </summary>
        public string? MaskFilePath { get; set; }

        /// <summary>
        /// Mask 图片二进制流（可选，与 MaskFilePath 二选一）。
        /// 预留接口，暂不实现。
        /// </summary>
        public Stream? MaskStream { get; set; }

        /// <summary>
        /// Mask 文件名（当使用 MaskStream 时需要提供）。
        /// 预留接口，暂不实现。
        /// </summary>
        public string? MaskFileName { get; set; }

        /// <summary>
        /// 返回图片数量，目前仅支持 1
        /// </summary>
        public int N { get; set; } = 1;

        /// <summary>
        /// 图片尺寸，支持 auto 和符合限制的尺寸
        /// </summary>
        public string Size { get; set; } = ImageSize.Square1024;

        /// <summary>
        /// 图片质量：low / medium / high / auto
        /// </summary>
        public string Quality { get; set; } = ImageQuality.High;

        /// <summary>
        /// 响应格式：url / b64_json
        /// </summary>
        public string ResponseFormat { get; set; } = ImageResponseFormat.Url;

        /// <summary>
        /// 输出格式：png / jpeg（不建议 webp）
        /// </summary>
        public string? OutputFormat { get; set; } = "png";

        /// <summary>
        /// JPEG 压缩质量（0-100），仅在 output_format 为 jpeg 时使用
        /// </summary>
        public int? OutputCompression { get; set; }

        /// <summary>
        /// 背景：建议默认值或 opaque，不支持 transparent
        /// </summary>
        public string? Background { get; set; }

        /// <summary>
        /// 安全审核：auto / low
        /// </summary>
        public string? Moderation { get; set; }

        /// <summary>
        /// 图片编辑保真度：可传 high，用于尽量保留原图主体 and 细节
        /// </summary>
        public string? InputFidelity { get; set; }

        /// <summary>
        /// 可选的用户标识，用于标记终端用户或业务来源
        /// </summary>
        public string? User { get; set; }

        /// <summary>
        /// 是否有有效的图片来源（文件路径列表、单个路径或流）
        /// </summary>
        public bool HasImage =>
            (ImageFilePaths is not null && ImageFilePaths.Count > 0) ||
            !string.IsNullOrWhiteSpace(ImageFilePath) ||
            ImageStream is not null;

        /// <summary>
        /// 是否有 Mask（预留）
        /// </summary>
        public bool HasMask =>
            !string.IsNullOrWhiteSpace(MaskFilePath) || MaskStream is not null;
    }

    /// <summary>
    /// 图片编辑保真度常量
    /// </summary>
    public static class InputFidelity
    {
        public const string High = "high";
    }
}
