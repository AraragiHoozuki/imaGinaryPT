using System.Text.Json.Serialization;

namespace imaGinaryPT.Models
{
    /// <summary>
    /// 可 JSON 序列化的任务记录，用于持久化存储。
    /// 不包含运行时对象（ImageSource, CancellationTokenSource 等）。
    /// </summary>
    public class TaskRecord
    {
        [JsonPropertyName("id")]
        public string Id { get; set; } = string.Empty;

        [JsonPropertyName("prompt")]
        public string Prompt { get; set; } = string.Empty;

        [JsonPropertyName("status")]
        public TaskStatus Status { get; set; } = TaskStatus.Pending;

        [JsonPropertyName("start_time")]
        public DateTime StartTime { get; set; }

        [JsonPropertyName("end_time")]
        public DateTime? EndTime { get; set; }

        [JsonPropertyName("elapsed_seconds")]
        public int ElapsedSeconds { get; set; }

        [JsonPropertyName("revised_prompt")]
        public string? RevisedPrompt { get; set; }

        [JsonPropertyName("image_url")]
        public string? ImageUrl { get; set; }

        [JsonPropertyName("local_image_path")]
        public string? LocalImagePath { get; set; }

        [JsonPropertyName("local_thumb_path")]
        public string? LocalThumbPath { get; set; }

        [JsonPropertyName("error_message")]
        public string? ErrorMessage { get; set; }

        [JsonPropertyName("image_width")]
        public int ImageWidth { get; set; }

        [JsonPropertyName("image_height")]
        public int ImageHeight { get; set; }

        [JsonPropertyName("tags")]
        public List<string> Tags { get; set; } = [];

        [JsonPropertyName("settings")]
        public RequestSnapshot Settings { get; set; } = new();

        // ── 互转方法 ──────────────────────────────────────────────────────────

        /// <summary>
        /// 从运行时 GenerationTask 创建持久化记录
        /// </summary>
        public static TaskRecord FromGenerationTask(GenerationTask task) => new()
        {
            Id = task.Id,
            Prompt = task.Prompt,
            Status = task.Status,
            StartTime = task.StartTime,
            EndTime = task.EndTime,
            ElapsedSeconds = task.ElapsedSeconds,
            RevisedPrompt = task.RevisedPrompt,
            ImageUrl = task.ImageUrl,
            LocalImagePath = task.LocalImagePath,
            LocalThumbPath = task.LocalThumbPath,
            ErrorMessage = task.ErrorMessage,
            ImageWidth = task.ImageWidth,
            ImageHeight = task.ImageHeight,
            Tags = task.Tags,
            Settings = task.Settings
        };

        /// <summary>
        /// 转换为运行时 GenerationTask（用于从持久化恢复）
        /// </summary>
        public GenerationTask ToGenerationTask()
        {
            var task = new GenerationTask
            {
                Id = Id,
                Prompt = Prompt,
                StartTime = StartTime,
                Settings = Settings
            };

            // 直接设置底层字段，避免触发不必要的 PropertyChanged
            task.SetRestoredState(
                status: Status,
                endTime: EndTime,
                elapsedSeconds: ElapsedSeconds,
                revisedPrompt: RevisedPrompt,
                imageUrl: ImageUrl,
                localImagePath: LocalImagePath,
                localThumbPath: LocalThumbPath,
                errorMessage: ErrorMessage,
                imageWidth: ImageWidth,
                imageHeight: ImageHeight,
                tags: Tags
            );

            // 从本地缩略图加载 ImageSource
            if (!string.IsNullOrEmpty(LocalThumbPath) && File.Exists(LocalThumbPath))
            {
                task.ThumbnailSource = ImageSource.FromFile(LocalThumbPath);
            }
            else if (!string.IsNullOrEmpty(LocalImagePath) && File.Exists(LocalImagePath))
            {
                task.ThumbnailSource = ImageSource.FromFile(LocalImagePath);
            }

            return task;
        }
    }
}
