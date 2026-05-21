using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace imaGinaryPT.Models
{
    /// <summary>
    /// 任务状态枚举
    /// </summary>
    public enum TaskStatus
    {
        Pending,
        Running,
        Success,
        Failed,
        Cancelled
    }

    /// <summary>
    /// 请求参数快照，用于在详情页回顾本次请求的设置
    /// </summary>
    public class RequestSnapshot
    {
        public string Model { get; set; } = string.Empty;
        public string Size { get; set; } = string.Empty;
        public string Quality { get; set; } = string.Empty;
        public string OutputFormat { get; set; } = string.Empty;
        public int? OutputCompression { get; set; }
        public string? Moderation { get; set; }
        public string ResponseFormat { get; set; } = string.Empty;
        public string ProfileName { get; set; } = string.Empty;
        public string ApiBaseUrl { get; set; } = string.Empty;
        public string Endpoint { get; set; } = string.Empty;
        public List<string> ReferenceImagePaths { get; set; } = [];
    }

    /// <summary>
    /// 图片生成任务的运行时跟踪模型，支持 UI 数据绑定
    /// </summary>
    public class GenerationTask : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged;

        // ── 基础属性 ──────────────────────────────────────────────────────────

        public string Id { get; set; } = Guid.NewGuid().ToString("N");
        public string Prompt { get; set; } = string.Empty;
        public DateTime StartTime { get; set; } = DateTime.Now;
        public RequestSnapshot Settings { get; set; } = new();

        /// <summary>
        /// CancellationTokenSource，仅在运行中的任务创建。
        /// 从持久化恢复的历史任务不需要。
        /// </summary>
        private CancellationTokenSource? _cts;
        public CancellationTokenSource Cts => _cts ??= new CancellationTokenSource();

        // ── 可变属性（触发 UI 更新）─────────────────────────────────────────

        private TaskStatus _status = TaskStatus.Pending;
        public TaskStatus Status
        {
            get => _status;
            set { _status = value; OnPropertyChanged(); OnPropertyChanged(nameof(StatusText)); OnPropertyChanged(nameof(StatusColor)); OnPropertyChanged(nameof(IsRunning)); }
        }

        private int _elapsedSeconds;
        public int ElapsedSeconds
        {
            get => _elapsedSeconds;
            set { _elapsedSeconds = value; OnPropertyChanged(); OnPropertyChanged(nameof(ElapsedDisplay)); }
        }

        private DateTime? _endTime;
        public DateTime? EndTime
        {
            get => _endTime;
            set { _endTime = value; OnPropertyChanged(); }
        }

        private ImageSource? _thumbnailSource;
        public ImageSource? ThumbnailSource
        {
            get => _thumbnailSource;
            set { _thumbnailSource = value; OnPropertyChanged(); OnPropertyChanged(nameof(HasThumbnail)); }
        }

        private string? _imageUrl;
        public string? ImageUrl
        {
            get => _imageUrl;
            set { _imageUrl = value; OnPropertyChanged(); }
        }

        private string? _base64Data;
        public string? Base64Data
        {
            get => _base64Data;
            set { _base64Data = value; OnPropertyChanged(); }
        }

        private string? _revisedPrompt;
        public string? RevisedPrompt
        {
            get => _revisedPrompt;
            set { _revisedPrompt = value; OnPropertyChanged(); }
        }

        private string? _errorMessage;
        public string? ErrorMessage
        {
            get => _errorMessage;
            set { _errorMessage = value; OnPropertyChanged(); }
        }

        // ── 本地存储路径 ──────────────────────────────────────────────────────

        private string? _localImagePath;
        public string? LocalImagePath
        {
            get => _localImagePath;
            set { _localImagePath = value; OnPropertyChanged(); }
        }

        private string? _localThumbPath;
        public string? LocalThumbPath
        {
            get => _localThumbPath;
            set { _localThumbPath = value; OnPropertyChanged(); }
        }

        private int _imageWidth;
        public int ImageWidth
        {
            get => _imageWidth;
            set { _imageWidth = value; OnPropertyChanged(); OnPropertyChanged(nameof(ResolutionDisplay)); }
        }

        private int _imageHeight;
        public int ImageHeight
        {
            get => _imageHeight;
            set { _imageHeight = value; OnPropertyChanged(); OnPropertyChanged(nameof(ResolutionDisplay)); }
        }

        private List<string> _tags = [];
        public List<string> Tags
        {
            get => _tags;
            set { _tags = value ?? []; OnPropertyChanged(); }
        }

        // ── 计算属性 ──────────────────────────────────────────────────────────

        public string PromptPreview => Prompt.Length > 50 ? Prompt[..50] + "..." : Prompt;

        public string ElapsedDisplay
        {
            get
            {
                var ts = TimeSpan.FromSeconds(ElapsedSeconds);
                return ts.TotalMinutes >= 1 ? $"{(int)ts.TotalMinutes:D2}:{ts.Seconds:D2}" : $"00:{ts.Seconds:D2}";
            }
        }

        public bool HasThumbnail => ThumbnailSource is not null;
        public bool IsRunning => Status == TaskStatus.Running || Status == TaskStatus.Pending;
        public bool HasResolution => ImageWidth > 0 && ImageHeight > 0;
        public string ResolutionDisplay => HasResolution ? $"{ImageWidth}×{ImageHeight}" : "";

        public string StatusText => Status switch
        {
            TaskStatus.Pending => "等待中",
            TaskStatus.Running => "生成中...",
            TaskStatus.Success => "完成",
            TaskStatus.Failed => "失败",
            TaskStatus.Cancelled => "已取消",
            _ => ""
        };

        public Color StatusColor => Status switch
        {
            TaskStatus.Pending => Colors.Gray,
            TaskStatus.Running => Color.FromArgb("#2196F3"),
            TaskStatus.Success => Color.FromArgb("#4CAF50"),
            TaskStatus.Failed => Color.FromArgb("#F44336"),
            TaskStatus.Cancelled => Colors.Gray,
            _ => Colors.Gray
        };

        // ── 从持久化恢复 ─────────────────────────────────────────────────────

        /// <summary>
        /// 批量设置恢复状态，避免逐个属性触发 PropertyChanged。
        /// 仅在 TaskRecord.ToGenerationTask() 中使用。
        /// </summary>
        public void SetRestoredState(
            TaskStatus status,
            DateTime? endTime,
            int elapsedSeconds,
            string? revisedPrompt,
            string? imageUrl,
            string? localImagePath,
            string? localThumbPath,
            string? errorMessage,
            int imageWidth = 0,
            int imageHeight = 0,
            List<string>? tags = null)
        {
            _status = status;
            _endTime = endTime;
            _elapsedSeconds = elapsedSeconds;
            _revisedPrompt = revisedPrompt;
            _imageUrl = imageUrl;
            _localImagePath = localImagePath;
            _localThumbPath = localThumbPath;
            _errorMessage = errorMessage;
            _imageWidth = imageWidth;
            _imageHeight = imageHeight;
            _tags = tags ?? [];
        }

        // ── INotifyPropertyChanged ────────────────────────────────────────────

        protected void OnPropertyChanged([CallerMemberName] string? name = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
