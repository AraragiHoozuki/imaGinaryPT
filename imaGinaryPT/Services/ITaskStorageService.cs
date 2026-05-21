using imaGinaryPT.Models;

namespace imaGinaryPT.Services
{
    /// <summary>
    /// Task 持久化存储服务接口
    /// </summary>
    public interface ITaskStorageService
    {
        /// <summary>
        /// 加载所有已保存的 Task（按创建时间降序）
        /// </summary>
        Task<List<GenerationTask>> LoadAllAsync();

        /// <summary>
        /// 保存或更新 Task 元数据
        /// </summary>
        Task SaveTaskAsync(GenerationTask task);

        /// <summary>
        /// 删除 Task 元数据文件
        /// </summary>
        Task DeleteTaskAsync(string taskId);

        /// <summary>
        /// 保存图片原始数据到本地，返回本地文件路径
        /// </summary>
        Task<string> SaveImageAsync(string taskId, byte[] imageBytes, string outputFormat);

        /// <summary>
        /// 生成并保存缩略图，返回缩略图本地路径
        /// </summary>
        Task<string?> SaveThumbnailAsync(string taskId, byte[] imageBytes);
    }
}
