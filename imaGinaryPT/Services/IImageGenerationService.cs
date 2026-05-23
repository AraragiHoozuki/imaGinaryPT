using imaGinaryPT.Models;

namespace imaGinaryPT.Services
{
    /// <summary>
    /// GPT Image 2 API 服务接口
    /// </summary>
    public interface IImageGenerationService
    {
        /// <summary>
        /// 发送文生图请求
        /// </summary>
        /// <param name="request">文生图请求参数</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>包含生成结果或错误信息的结果对象</returns>
        Task<ImageGenerationResult> GenerateImageAsync(
            ImageGenerationRequest request,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// 发送图片编辑请求（multipart/form-data 上传）
        /// </summary>
        /// <param name="request">图片编辑请求参数，包含要编辑的图片</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>包含编辑结果或错误信息的结果对象</returns>
        Task<ImageGenerationResult> EditImageAsync(
            ImageEditRequest request,
            CancellationToken cancellationToken = default);

        /// <summary>
        /// 验证 API Key 是否已配置
        /// </summary>
        bool IsConfigured { get; }

        /// <summary>
        /// 更新 API 配置（Key、Base URL 和超时时间）
        /// </summary>
        void UpdateConfiguration(string apiKey, string baseUrl, int timeoutSeconds = 600, string apiFormat = "gpt-image");
    }

    /// <summary>
    /// API 调用结果封装，避免异常驱动的控制流
    /// </summary>
    public class ImageGenerationResult
    {
        public bool IsSuccess { get; private init; }
        public ImageGenerationResponse? Response { get; private init; }
        public string? ErrorMessage { get; private init; }
        public string? RawResponse { get; private init; }
        public Exception? Exception { get; private init; }

        public static ImageGenerationResult Success(ImageGenerationResponse response)
            => new() { IsSuccess = true, Response = response };

        public static ImageGenerationResult Failure(string errorMessage, Exception? ex = null, string? rawResponse = null)
            => new() { IsSuccess = false, ErrorMessage = errorMessage, Exception = ex, RawResponse = rawResponse };
    }
}
