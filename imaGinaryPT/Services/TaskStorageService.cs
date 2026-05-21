using System.Text.Json;
using imaGinaryPT.Models;

namespace imaGinaryPT.Services
{
    /// <summary>
    /// 基于文件系统的 Task 持久化存储服务。
    /// 存储结构：{AppDataDirectory}/tasks/{taskId}.json
    /// 图片统一存储在 blobs/ 目录（由 BlobStorageService 管理）
    /// </summary>
    public class TaskStorageService : ITaskStorageService
    {
        private const string TasksFolder = "tasks";
        private const int ThumbMaxSize = 200;

        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower
        };

        private readonly string _basePath;
        private readonly SemaphoreSlim _lock = new(1, 1);
        private readonly IBlobStorageService _blobService;

        public TaskStorageService(IBlobStorageService blobService)
        {
            _blobService = blobService;
            _basePath = Path.Combine(FileSystem.AppDataDirectory, TasksFolder);
            Directory.CreateDirectory(_basePath);
        }

        /// <inheritdoc/>
        public async Task<List<GenerationTask>> LoadAllAsync()
        {
            var tasks = new List<GenerationTask>();
            if (!Directory.Exists(_basePath)) return tasks;

            foreach (var file in Directory.GetFiles(_basePath, "*.json"))
            {
                try
                {
                    var json = await File.ReadAllTextAsync(file).ConfigureAwait(false);
                    var record = JsonSerializer.Deserialize<TaskRecord>(json, JsonOptions);
                    if (record is not null)
                        tasks.Add(record.ToGenerationTask());
                }
                catch { }
            }

            // 兼容旧版目录结构（tasks/{id}/meta.json）
            foreach (var dir in Directory.GetDirectories(_basePath))
            {
                var metaFile = Path.Combine(dir, "meta.json");
                if (!File.Exists(metaFile)) continue;
                try
                {
                    var json = await File.ReadAllTextAsync(metaFile).ConfigureAwait(false);
                    var record = JsonSerializer.Deserialize<TaskRecord>(json, JsonOptions);
                    if (record is not null)
                        tasks.Add(record.ToGenerationTask());
                }
                catch { }
            }

            tasks.Sort((a, b) => b.StartTime.CompareTo(a.StartTime));
            return tasks;
        }

        /// <inheritdoc/>
        public async Task SaveTaskAsync(GenerationTask task)
        {
            await _lock.WaitAsync().ConfigureAwait(false);
            try
            {
                var record = TaskRecord.FromGenerationTask(task);
                var json = JsonSerializer.Serialize(record, JsonOptions);
                await File.WriteAllTextAsync(GetTaskFile(task.Id), json).ConfigureAwait(false);
            }
            finally
            {
                _lock.Release();
            }
        }

        /// <inheritdoc/>
        public async Task DeleteTaskAsync(string taskId)
        {
            await _lock.WaitAsync().ConfigureAwait(false);
            try
            {
                var file = GetTaskFile(taskId);
                if (File.Exists(file))
                    File.Delete(file);

                // 兼容清理旧版目录
                var legacyDir = Path.Combine(_basePath, taskId);
                if (Directory.Exists(legacyDir))
                    Directory.Delete(legacyDir, recursive: true);
            }
            finally
            {
                _lock.Release();
            }
        }

        /// <inheritdoc/>
        public async Task<string> SaveImageAsync(string taskId, byte[] imageBytes, string outputFormat)
        {
            string ext = outputFormat.ToLowerInvariant() switch
            {
                "jpeg" or "jpg" => ".jpg",
                "webp" => ".webp",
                _ => ".png"
            };
            return await _blobService.SaveBlobAsync(imageBytes, ext);
        }

        /// <inheritdoc/>
        public async Task<string?> SaveThumbnailAsync(string taskId, byte[] imageBytes)
        {
            try
            {
                using var stream = new MemoryStream(imageBytes);
                var image = Microsoft.Maui.Graphics.Platform.PlatformImage.FromStream(stream);
                if (image is null) return null;

                float scale = Math.Min(
                    (float)ThumbMaxSize / image.Width,
                    (float)ThumbMaxSize / image.Height);

                byte[] thumbBytes;
                if (scale >= 1.0f)
                {
                    thumbBytes = imageBytes;
                }
                else
                {
                    int thumbWidth = (int)(image.Width * scale);
                    int thumbHeight = (int)(image.Height * scale);
                    var resized = image.Resize(thumbWidth, thumbHeight, Microsoft.Maui.Graphics.ResizeMode.Fit);
                    if (resized is null) return null;

                    using var output = new MemoryStream();
                    await Task.Run(() => resized.Save(output, Microsoft.Maui.Graphics.ImageFormat.Jpeg, 0.75f))
                        .ConfigureAwait(false);
                    thumbBytes = output.ToArray();
                    resized.Dispose();
                }

                image.Dispose();
                return await _blobService.SaveBlobAsync(thumbBytes, ".jpg");
            }
            catch
            {
                return null;
            }
        }

        private string GetTaskFile(string taskId)
            => Path.Combine(_basePath, $"{taskId}.json");
    }
}