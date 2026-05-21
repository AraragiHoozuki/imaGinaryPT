using System.Collections.ObjectModel;
using imaGinaryPT.Models;
using imaGinaryPT.Pages;
using imaGinaryPT.Services;

namespace imaGinaryPT
{
    public partial class MainPage : ContentPage
    {
        // ── 服务 ──────────────────────────────────────────────────────────────

        private readonly IImageGenerationService _imageService;
        private readonly IProfileService _profileService;
        private readonly ITaskStorageService _taskStorage;
        private readonly IBlobStorageService _blobService;

        // ── 数据 ──────────────────────────────────────────────────────────────

        public static MainPage? Instance { get; private set; }
        public ObservableCollection<GenerationTask> Tasks { get; } = [];
        public List<GenerationTask> AllTasks { get; } = [];
        private string? _activeTagFilter;
        private IDispatcherTimer? _timer;
        private bool _isUpdatingProfilePicker;
        private bool _tasksLoaded;

        // ── 参考图状态 ────────────────────────────────────────────────────────

        /// <summary>多张参考图集合</summary>
        public ObservableCollection<ReferenceImageItem> ReferenceImages { get; } = new();

        /// <summary>是否有参考图</summary>
        private bool HasReferenceImage => ReferenceImages.Count > 0;

        // ── 构造函数 ──────────────────────────────────────────────────────────

        public MainPage(
            IImageGenerationService imageService,
            IProfileService profileService,
            ITaskStorageService taskStorage,
            IBlobStorageService blobService)
        {
            InitializeComponent();
            Instance = this;

            _imageService = imageService;
            _profileService = profileService;
            _taskStorage = taskStorage;
            _blobService = blobService;

            InitializePickers();
            TaskListView.ItemsSource = Tasks;

#if WINDOWS
            MenuBtn.IsVisible = false;
#endif

            _profileService.ProfilesChanged += (_, _) =>
                MainThread.BeginInvokeOnMainThread(RefreshProfilePicker);
            _profileService.ActiveProfileChanged += (_, _) =>
                MainThread.BeginInvokeOnMainThread(RefreshProfilePicker);

            SubscribeMessages();
        }

        private void SubscribeMessages()
        {
            TaskActionBus.RegenerateRequested += task =>
                MainThread.BeginInvokeOnMainThread(() => RegenerateFromTask(task));
            TaskActionBus.ReuseConfigRequested += task =>
                MainThread.BeginInvokeOnMainThread(() => ApplyConfigFromTask(task));
            TaskActionBus.UseAsReferenceRequested += task =>
                MainThread.BeginInvokeOnMainThread(() => UseImageAsReference(task));
            TaskActionBus.DeleteRequested += task =>
                MainThread.BeginInvokeOnMainThread(async () => await DeleteTaskAsync(task));
            TaskActionBus.TagsChanged += _ =>
                MainThread.BeginInvokeOnMainThread(RefreshFilteredTasks);
        }

        protected override async void OnAppearing()
        {
            base.OnAppearing();
            RefreshProfilePicker();
            StartTimer();

            // 首次加载持久化的 Task
            if (!_tasksLoaded)
            {
                _tasksLoaded = true;
                await LoadPersistedTasksAsync();
            }
        }

        protected override void OnDisappearing()
        {
            base.OnDisappearing();
            StopTimer();
        }

        protected override void OnHandlerChanged()
        {
            base.OnHandlerChanged();
#if WINDOWS
            if (PromptEditor.Handler?.PlatformView is Microsoft.UI.Xaml.Controls.TextBox textBox)
            {
                textBox.Paste -= OnPlatformPaste;
                textBox.Paste += OnPlatformPaste;
            }
#elif ANDROID
            if (PromptEditor.Handler?.PlatformView is Android.Widget.EditText editText)
            {
                var mimeTypes = new string[] { "image/*" };
                AndroidX.Core.View.ViewCompat.SetOnReceiveContentListener(
                    editText,
                    mimeTypes,
                    new AndroidReceiveContentListener(this));
            }
#endif
        }

        // ── 持久化加载 ────────────────────────────────────────────────────────

        private async Task LoadPersistedTasksAsync()
        {
            try
            {
                var saved = await _taskStorage.LoadAllAsync();
                AllTasks.AddRange(saved);
                foreach (var task in saved)
                {
                    Tasks.Add(task);
                }
                UpdateEmptyState();
            }
            catch
            {
                // 静默失败，不影响正常使用
            }
        }

        // ── Picker 初始化 ─────────────────────────────────────────────────────

        private void InitializePickers()
        {
            SizePicker.ItemsSource = ImageSize.DisplayLabels;
            SizePicker.SelectedIndex = 0; // auto

            QualityPicker.ItemsSource = ImageQuality.AllQualities;
            QualityPicker.SelectedIndex = 3; // high

            OutputFormatPicker.ItemsSource = new[] { "png", "jpeg" };
            OutputFormatPicker.SelectedIndex = 0;

            ModerationPicker.ItemsSource = new[] { "auto", "low" };
            ModerationPicker.SelectedIndex = 0;
        }

        private void RefreshProfilePicker()
        {
            _isUpdatingProfilePicker = true;
            try
            {
                var profiles = _profileService.GetAllProfiles();
                var activeProfile = _profileService.ActiveProfile;

                ProfilePicker.ItemsSource = profiles.Select(p => p.Name).ToList();

                if (activeProfile is not null)
                {
                    var idx = profiles.ToList().FindIndex(p => p.Id == activeProfile.Id);
                    if (idx >= 0) ProfilePicker.SelectedIndex = idx;
                }
                else
                {
                    ProfilePicker.SelectedIndex = -1;
                }
            }
            finally
            {
                _isUpdatingProfilePicker = false;
            }
        }

        // ── 计时器 ────────────────────────────────────────────────────────────

        private void StartTimer()
        {
            if (_timer is not null) return;
            _timer = Dispatcher.CreateTimer();
            _timer.Interval = TimeSpan.FromSeconds(1);
            _timer.Tick += OnTimerTick;
            _timer.Start();
        }

        private void StopTimer()
        {
            _timer?.Stop();
            _timer = null;
        }

        private void OnTimerTick(object? sender, EventArgs e)
        {
            foreach (var task in Tasks)
            {
                if (task.IsRunning)
                {
                    task.ElapsedSeconds = (int)(DateTime.Now - task.StartTime).TotalSeconds;
                }
            }
        }

        // ── 事件处理 ──────────────────────────────────────────────────────────

        private bool _isPanelCollapsed;

        private async void OnTogglePanelClicked(object sender, EventArgs e)
        {
            _isPanelCollapsed = !_isPanelCollapsed;
            TogglePanelBtn.IsEnabled = false;

            if (_isPanelCollapsed)
            {
                await Task.WhenAll(
                    SettingsContent.FadeTo(0, 200, Easing.CubicIn),
                    SettingsContent.TranslateTo(0, 30, 200, Easing.CubicIn),
                    TogglePanelBtn.RotateXTo(180, 200)
                );
                SettingsContent.IsVisible = false;
                TogglePanelBtn.Text = "▲";
                TogglePanelBtn.RotationX = 0;
            }
            else
            {
                SettingsContent.TranslationY = -30;
                SettingsContent.Opacity = 0;
                SettingsContent.IsVisible = true;
                await Task.WhenAll(
                    SettingsContent.FadeTo(1, 250, Easing.CubicOut),
                    SettingsContent.TranslateTo(0, 0, 250, Easing.CubicOut),
                    TogglePanelBtn.RotateXTo(180, 200)
                );
                TogglePanelBtn.Text = "▼";
                TogglePanelBtn.RotationX = 0;
            }

            TogglePanelBtn.IsEnabled = true;
        }

        private async void OnGenerateClicked(object sender, EventArgs e)
        {
            var prompt = PromptEditor.Text?.Trim();
            if (string.IsNullOrWhiteSpace(prompt))
            {
                await DisplayAlert("提示", "请输入提示词", "确定");
                return;
            }

            if (!_imageService.IsConfigured)
            {
                await DisplayAlert("提示", "请先配置 Profile（API Key）", "确定");
                return;
            }

            // 参考图校验
            bool useEditApi = HasReferenceImage;
            if (useEditApi)
            {
                var missingFiles = ReferenceImages.Where(x => !File.Exists(x.FilePath)).ToList();
                if (missingFiles.Count > 0)
                {
                    await DisplayAlert("提示", "部分参考图文件不存在或已被移动，已自动清理", "确定");
                    foreach (var missing in missingFiles)
                    {
                        ReferenceImages.Remove(missing);
                    }
                    UpdateReferenceImagesUI();
                    return;
                }
            }

            // 获取当前活跃 Profile 的配置
            var activeProfile = _profileService.ActiveProfile;
            string model = activeProfile?.Model ?? "gpt-image-2";
            string responseFormat = activeProfile?.ResponseFormat ?? ImageResponseFormat.Url;

            // 解析尺寸
            string size = ResolveSelectedSize();
            if (size == "__error__") return;

            string quality = QualityPicker.SelectedItem as string ?? ImageQuality.High;
            string outputFormat = OutputFormatPicker.SelectedItem as string ?? "png";
            string? moderation = ModerationPicker.SelectedItem as string;
            int? compression = (outputFormat == "jpeg" && CompressionSlider is not null)
                ? (int)CompressionSlider.Value : null;

            // 创建任务卡片
            var task = new GenerationTask
            {
                Prompt = prompt,
                Status = Models.TaskStatus.Running,
                StartTime = DateTime.Now,
                Settings = new RequestSnapshot
                {
                    Model = model,
                    Size = size,
                    Quality = quality,
                    OutputFormat = outputFormat,
                    OutputCompression = compression,
                    Moderation = moderation,
                    ResponseFormat = responseFormat,
                    ProfileName = activeProfile?.Name ?? "未知",
                    ApiBaseUrl = activeProfile?.ApiBaseUrl ?? "",
                    Endpoint = useEditApi ? "/v1/images/edits" : "/v1/images/generations",
                    ReferenceImagePaths = []
                }
            };

            // 记录参考图路径（blob 内的直接引用，外部文件先存入 blob）
            if (useEditApi)
            {
                foreach (var refImg in ReferenceImages)
                {
                    if (!File.Exists(refImg.FilePath)) continue;

                    if (_blobService.IsBlobPath(refImg.FilePath))
                    {
                        task.Settings.ReferenceImagePaths.Add(refImg.FilePath);
                    }
                    else
                    {
                        var blobPath = await _blobService.SaveBlobFromFileAsync(refImg.FilePath);
                        task.Settings.ReferenceImagePaths.Add(blobPath);
                    }
                }
            }

            AllTasks.Insert(0, task);
            Tasks.Insert(0, task);
            UpdateEmptyState();

            // 立即持久化（Running 状态）
            _ = _taskStorage.SaveTaskAsync(task);

            // 清空输入（参考图保留，方便连续编辑）
            if (Preferences.Get("ClearPromptAfterSubmit", true))
                PromptEditor.Text = string.Empty;

            // 异步执行请求
            if (useEditApi)
            {
                var editRequest = new ImageEditRequest
                {
                    Model = model,
                    Prompt = prompt,
                    ImageFilePaths = ReferenceImages.Select(x => x.FilePath).ToList(),
                    ImageFilePath = ReferenceImages.FirstOrDefault()?.FilePath ?? string.Empty,
                    Size = size,
                    Quality = quality,
                    OutputFormat = outputFormat,
                    OutputCompression = compression,
                    Moderation = moderation,
                    ResponseFormat = responseFormat
                };
                _ = ExecuteRequestAsync(task, outputFormat,
                    () => _imageService.EditImageAsync(editRequest, task.Cts.Token));
            }
            else
            {
                var genRequest = new ImageGenerationRequest
                {
                    Model = model,
                    Prompt = prompt,
                    Size = size,
                    Quality = quality,
                    OutputFormat = outputFormat,
                    OutputCompression = compression,
                    Moderation = moderation,
                    ResponseFormat = responseFormat
                };
                _ = ExecuteRequestAsync(task, outputFormat,
                    () => _imageService.GenerateImageAsync(genRequest, task.Cts.Token));
            }
        }

        /// <summary>
        /// 统一的请求执行方法，处理 Generate 和 Edit 两种 API 的结果
        /// </summary>
        private async Task ExecuteRequestAsync(
            GenerationTask task,
            string outputFormat,
            Func<Task<ImageGenerationResult>> apiCall)
        {
            try
            {
                var result = await apiCall();

                // 获取图片数据
                byte[]? imageBytes = null;

                if (result.IsSuccess && result.Response?.Data is { Count: > 0 } data)
                {
                    var imageData = data[0];

                    await MainThread.InvokeOnMainThreadAsync(() =>
                    {
                        task.EndTime = DateTime.Now;
                        task.ElapsedSeconds = (int)(task.EndTime.Value - task.StartTime).TotalSeconds;
                        task.RevisedPrompt = imageData.RevisedPrompt;
                        task.ImageUrl = imageData.Url;
                    });

                    // 获取原始图片字节
                    if (imageData.HasBase64)
                    {
                        imageBytes = Convert.FromBase64String(imageData.Base64Json!);
                    }
                    else if (imageData.HasUrl)
                    {
                        try
                        {
                            using var http = new HttpClient();
                            http.DefaultRequestHeaders.UserAgent.ParseAdd("imaGinaryPT/1.0 (MAUI)");
                            imageBytes = await http.GetByteArrayAsync(imageData.Url!);
                        }
                        catch
                        {
                            // 下载失败，仍标记成功但无本地图片
                        }
                    }

                    // 保存图片到本地
                    if (imageBytes is not null)
                    {
                        // 获取图片分辨率
                        int imgW = 0, imgH = 0;
                        try
                        {
                            using var ms = new MemoryStream(imageBytes);
                            var img = Microsoft.Maui.Graphics.Platform.PlatformImage.FromStream(ms);
                            if (img is not null)
                            {
                                imgW = (int)img.Width;
                                imgH = (int)img.Height;
                                img.Dispose();
                            }
                        }
                        catch { }

                        try
                        {
                            var localPath = await _taskStorage.SaveImageAsync(task.Id, imageBytes, outputFormat);
                            var thumbPath = await _taskStorage.SaveThumbnailAsync(task.Id, imageBytes);

                            await MainThread.InvokeOnMainThreadAsync(() =>
                            {
                                task.LocalImagePath = localPath;
                                task.LocalThumbPath = thumbPath;
                                task.ImageWidth = imgW;
                                task.ImageHeight = imgH;

                                if (thumbPath is not null && File.Exists(thumbPath))
                                    task.ThumbnailSource = ImageSource.FromFile(thumbPath);
                                else if (File.Exists(localPath))
                                    task.ThumbnailSource = ImageSource.FromFile(localPath);

                                task.Status = Models.TaskStatus.Success;
                            });
                        }
                        catch
                        {
                            await MainThread.InvokeOnMainThreadAsync(() =>
                            {
                                if (!string.IsNullOrEmpty(task.ImageUrl))
                                    task.ThumbnailSource = ImageSource.FromUri(new Uri(task.ImageUrl));
                                task.Status = Models.TaskStatus.Success;
                            });
                        }
                    }
                    else
                    {
                        await MainThread.InvokeOnMainThreadAsync(() =>
                        {
                            if (!string.IsNullOrEmpty(task.ImageUrl))
                                task.ThumbnailSource = ImageSource.FromUri(new Uri(task.ImageUrl));
                            task.Status = Models.TaskStatus.Success;
                        });
                    }
                }
                else
                {
                    await MainThread.InvokeOnMainThreadAsync(() =>
                    {
                        task.EndTime = DateTime.Now;
                        task.ElapsedSeconds = (int)(task.EndTime.Value - task.StartTime).TotalSeconds;
                        task.ErrorMessage = result.ErrorMessage ?? "未知错误";
                        task.Status = Models.TaskStatus.Failed;
                    });
                }
            }
            catch (OperationCanceledException)
            {
                await MainThread.InvokeOnMainThreadAsync(() =>
                {
                    task.EndTime = DateTime.Now;
                    task.Status = Models.TaskStatus.Cancelled;
                });
            }
            catch (Exception ex)
            {
                await MainThread.InvokeOnMainThreadAsync(() =>
                {
                    task.EndTime = DateTime.Now;
                    task.ErrorMessage = ex.Message;
                    task.Status = Models.TaskStatus.Failed;
                });
            }

            // 最终持久化
            await _taskStorage.SaveTaskAsync(task);
        }

        // ── 参考图处理 ────────────────────────────────────────────────────────

        private async void OnPickReferenceImage(object sender, EventArgs e)
        {
            try
            {
                var results = await FilePicker.PickMultipleAsync(new PickOptions
                {
                    PickerTitle = "选择参考图片（可多选）",
                    FileTypes = FilePickerFileType.Images
                });

                if (results is null) return;

                foreach (var result in results)
                {
                    ReferenceImages.Add(new ReferenceImageItem
                    {
                        FilePath = result.FullPath,
                        DisplayName = result.FileName,
                        IsPasted = false
                    });
                }

                UpdateReferenceImagesUI();
            }
            catch (Exception ex)
            {
                await DisplayAlert("错误", $"选择文件失败：{ex.Message}", "确定");
            }
        }

        private async void OnPasteReferenceImage(object sender, EventArgs e)
        {
            await HandlePasteReferenceImageInternal();
        }

        private async Task HandlePasteReferenceImageInternal()
        {
            try
            {
                var (imageBytes, clipboardFilePath) = await GetClipboardImageAsync();

                if (clipboardFilePath is not null && File.Exists(clipboardFilePath))
                {
                    var fileName = Path.GetFileName(clipboardFilePath);
                    ReferenceImages.Add(new ReferenceImageItem
                    {
                        FilePath = clipboardFilePath,
                        DisplayName = fileName,
                        IsPasted = false
                    });
                    UpdateReferenceImagesUI();
                    return;
                }

                if (imageBytes is null || imageBytes.Length == 0)
                {
                    await DisplayAlert("提示", "剪贴板中没有可用的图片数据（或已复制的文件不是图片）", "确定");
                    return;
                }

                await AddPastedReferenceImageBytesAsync(imageBytes);
            }
            catch (Exception ex)
            {
                await DisplayAlert("错误", $"粘贴图片失败：{ex.Message}", "确定");
            }
        }

        private async Task AddPastedReferenceImageBytesAsync(byte[] imageBytes)
        {
            if (imageBytes is null || imageBytes.Length == 0) return;

            // 剪贴板位图可能不是标准 PNG/JPEG 编码，需要重新编码为 PNG
            byte[] pngBytes;
            try
            {
                using var inputStream = new MemoryStream(imageBytes);
                var image = Microsoft.Maui.Graphics.Platform.PlatformImage.FromStream(inputStream);
                if (image is null) return;

                using var outputStream = new MemoryStream();
                image.Save(outputStream, Microsoft.Maui.Graphics.ImageFormat.Png);
                pngBytes = outputStream.ToArray();
                image.Dispose();
            }
            catch
            {
                // 如果解码失败，尝试直接使用原始字节（可能本身就是有效图片）
                pngBytes = imageBytes;
            }

            string blobPath = await _blobService.SaveBlobAsync(pngBytes, ".png");

            ReferenceImages.Add(new ReferenceImageItem
            {
                FilePath = blobPath,
                DisplayName = Path.GetFileName(blobPath),
                IsPasted = true
            });

            UpdateReferenceImagesUI();
        }

        private void OnRemoveReferenceImage(object sender, EventArgs e)
        {
            ClearReferenceImage();
        }

        private void OnRemoveSingleReferenceImage(object? sender, EventArgs e)
        {
            if (sender is BindableObject bindable && bindable.BindingContext is ReferenceImageItem item)
            {
                ReferenceImages.Remove(item);
                UpdateReferenceImagesUI();
            }
        }

        private void ClearReferenceImage()
        {
            ReferenceImages.Clear();
            UpdateReferenceImagesUI();
        }

        private void UpdateReferenceImagesUI()
        {
            RefImagePreviewContainer.Children.Clear();

            if (ReferenceImages.Count == 0)
            {
                RefImagePreviewContainer.IsVisible = false;
                EditModeIndicator.IsVisible = false;
                GenerateBtn.Text = "✨ 生成图片";
                return;
            }

            RefImagePreviewContainer.IsVisible = true;
            EditModeIndicator.IsVisible = true;
            GenerateBtn.Text = "✏️ 编辑图片";

            for (int i = 0; i < ReferenceImages.Count; i++)
            {
                var item = ReferenceImages[i];
                var index = i;

                var cardFrame = new Frame
                {
                    CornerRadius = 6,
                    Padding = new Thickness(3),
                    HasShadow = false,
                    BorderColor = Color.FromArgb("#353560"),
                    BackgroundColor = Color.FromArgb("#252545"),
                    HeightRequest = 52,
                    WidthRequest = 80,
                    VerticalOptions = LayoutOptions.Center,
                    Margin = new Thickness(0, 0, 6, 6)
                };

                var grid = new Grid
                {
                    ColumnDefinitions = new ColumnDefinitionCollection
                    {
                        new ColumnDefinition { Width = GridLength.Auto },
                        new ColumnDefinition { Width = GridLength.Star }
                    },
                    RowDefinitions = new RowDefinitionCollection
                    {
                        new RowDefinition { Height = GridLength.Star },
                        new RowDefinition { Height = GridLength.Auto }
                    },
                    ColumnSpacing = 4,
                    RowSpacing = 0
                };

                var thumbFrame = new Frame
                {
                    CornerRadius = 4,
                    Padding = 0,
                    HasShadow = false,
                    BorderColor = Colors.Transparent,
                    WidthRequest = 44,
                    HeightRequest = 44,
                    IsClippedToBounds = true,
                    VerticalOptions = LayoutOptions.Center
                };

                var img = new Image
                {
                    Source = ImageSource.FromFile(item.FilePath),
                    Aspect = Aspect.AspectFill
                };
                thumbFrame.Content = img;
                grid.Children.Add(thumbFrame);
                Grid.SetColumn(thumbFrame, 0);
                Grid.SetRowSpan(thumbFrame, 2);

                var closeLabel = new Label
                {
                    Text = "✕",
                    TextColor = Color.FromArgb("#ff6b6b"),
                    FontSize = 12,
                    FontAttributes = FontAttributes.Bold,
                    WidthRequest = 22,
                    HeightRequest = 22,
                    HorizontalTextAlignment = TextAlignment.Center,
                    VerticalTextAlignment = TextAlignment.Center,
                    VerticalOptions = LayoutOptions.Start,
                    HorizontalOptions = LayoutOptions.Center,
                    BindingContext = item
                };

                var closeTap = new TapGestureRecognizer();
                closeTap.Tapped += (s, e) => {
                    OnRemoveSingleReferenceImage(closeLabel, e);
                };
                closeLabel.GestureRecognizers.Add(closeTap);

                grid.Children.Add(closeLabel);
                Grid.SetColumn(closeLabel, 1);
                Grid.SetRow(closeLabel, 0);

                if (index > 0)
                {
                    var moveLabel = new Label
                    {
                        Text = "",
                        FontFamily = "MaterialIcons",
                        TextColor = Color.FromArgb("#CAC4D0"),
                        FontSize = 14,
                        WidthRequest = 22,
                        HeightRequest = 18,
                        HorizontalTextAlignment = TextAlignment.Center,
                        VerticalTextAlignment = TextAlignment.Center,
                        VerticalOptions = LayoutOptions.End,
                        HorizontalOptions = LayoutOptions.Center
                    };
                    var moveTap = new TapGestureRecognizer();
                    moveTap.Tapped += (_, _) =>
                    {
                        var idx = ReferenceImages.IndexOf(item);
                        if (idx > 0)
                        {
                            ReferenceImages.Move(idx, idx - 1);
                            UpdateReferenceImagesUI();
                        }
                    };
                    moveLabel.GestureRecognizers.Add(moveTap);
                    grid.Children.Add(moveLabel);
                    Grid.SetColumn(moveLabel, 1);
                    Grid.SetRow(moveLabel, 1);
                }

                cardFrame.Content = grid;
                RefImagePreviewContainer.Children.Add(cardFrame);
            }
        }



#if WINDOWS
        private async void OnPlatformPaste(object sender, Microsoft.UI.Xaml.Controls.TextControlPasteEventArgs e)
        {
            try
            {
                var package = Windows.ApplicationModel.DataTransfer.Clipboard.GetContent();
                if (package.Contains(Windows.ApplicationModel.DataTransfer.StandardDataFormats.Bitmap) ||
                    package.Contains(Windows.ApplicationModel.DataTransfer.StandardDataFormats.StorageItems))
                {
                    e.Handled = true;
                    await Dispatcher.DispatchAsync(async () =>
                    {
                        await HandlePasteReferenceImageInternal();
                    });
                }
            }
            catch { }
        }
#endif

        /// <summary>
        /// 获取剪贴板中的图片数据或文件路径（支持 Windows 和 Android，在 UI 线程上运行以防止 COM 线程错误）
        /// </summary>
        private static async Task<(byte[]? Bytes, string? FilePath)> GetClipboardImageAsync()
        {
#if WINDOWS
            try
            {
                var package = Windows.ApplicationModel.DataTransfer.Clipboard.GetContent();
                if (package.Contains(Windows.ApplicationModel.DataTransfer.StandardDataFormats.Bitmap))
                {
                    var bitmapRef = await package.GetBitmapAsync();
                    using var stream = await bitmapRef.OpenReadAsync();
                    using var ms = new MemoryStream();
                    await stream.AsStreamForRead().CopyToAsync(ms);
                    return (ms.ToArray(), (string?)null);
                }
                else if (package.Contains(Windows.ApplicationModel.DataTransfer.StandardDataFormats.StorageItems))
                {
                    var items = await package.GetStorageItemsAsync();
                    if (items.Count > 0 && items[0] is Windows.Storage.IStorageFile file)
                    {
                        var ext = Path.GetExtension(file.Path).ToLowerInvariant();
                        if (ext == ".png" || ext == ".jpg" || ext == ".jpeg" || ext == ".gif" || ext == ".bmp" || ext == ".webp")
                        {
                            return ((byte[]?)null, file.Path);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Windows Clipboard error: {ex}");
            }
#elif ANDROID
            try
            {
                var context = Microsoft.Maui.ApplicationModel.Platform.CurrentActivity ?? Android.App.Application.Context;
                var clipboard = (Android.Content.ClipboardManager?)context.GetSystemService(Android.Content.Context.ClipboardService);
                if (clipboard != null && clipboard.HasPrimaryClip)
                {
                    var clipData = clipboard.PrimaryClip;
                    if (clipData != null && clipData.ItemCount > 0)
                    {
                        var item = clipData.GetItemAt(0);
                        var uri = item?.Uri;
                        if (uri != null)
                        {
                            var resolver = context.ContentResolver;
                            var type = resolver?.GetType(uri);
                            if (type != null && type.StartsWith("image/"))
                            {
                                using var stream = resolver.OpenInputStream(uri);
                                if (stream != null)
                                {
                                    using var ms = new MemoryStream();
                                    await stream.CopyToAsync(ms);
                                    return (ms.ToArray(), null);
                                }
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Android Clipboard error: {ex}");
            }
#endif
            await Task.CompletedTask;
            return ((byte[]?)null, (string?)null);
        }

        private async void OnTaskTapped(object? sender, TappedEventArgs e)
        {
            if (sender is VisualElement element && element.BindingContext is GenerationTask task)
            {
                await Shell.Current.GoToAsync(nameof(TaskDetailPage), new Dictionary<string, object>
                {
                    ["Task"] = task
                });
            }
        }

        private async void OnDeleteTaskClicked(object sender, EventArgs e)
        {
            if (sender is VisualElement element && element.BindingContext is GenerationTask task)
            {
                bool confirm = await DisplayAlert("删除确认",
                    $"确定删除此任务？\n\n{task.PromptPreview}",
                    "删除", "取消");

                if (confirm)
                {
                    await DeleteTaskAsync(task);
                }
            }
        }

        private void OnTaskRegenerateClicked(object sender, EventArgs e)
        {
            if (sender is VisualElement el && el.BindingContext is GenerationTask task)
                RegenerateFromTask(task);
        }

        private void OnTaskReuseConfigClicked(object sender, EventArgs e)
        {
            if (sender is VisualElement el && el.BindingContext is GenerationTask task)
                ApplyConfigFromTask(task);
        }

        private void OnTaskUseAsRefClicked(object sender, EventArgs e)
        {
            if (sender is VisualElement el && el.BindingContext is GenerationTask task)
                UseImageAsReference(task);
        }

        private void RegenerateFromTask(GenerationTask source)
        {
            ApplyConfigFromTask(source);
            OnGenerateClicked(this, EventArgs.Empty);
        }

        private void ApplyConfigFromTask(GenerationTask source)
        {
            var s = source.Settings;
            PromptEditor.Text = source.Prompt;

            // Size
            var sizeValues = ImageSize.AllSizes;
            int sizeIdx = Array.IndexOf(sizeValues, s.Size);
            if (sizeIdx >= 0 && sizeIdx < SizePicker.Items.Count)
                SizePicker.SelectedIndex = sizeIdx;

            // Quality
            int qIdx = Array.IndexOf(ImageQuality.AllQualities, s.Quality);
            if (qIdx >= 0 && qIdx < QualityPicker.Items.Count)
                QualityPicker.SelectedIndex = qIdx;

            // Output format
            for (int i = 0; i < OutputFormatPicker.Items.Count; i++)
            {
                if (OutputFormatPicker.Items[i] == s.OutputFormat)
                { OutputFormatPicker.SelectedIndex = i; break; }
            }

            // Compression
            if (s.OutputCompression.HasValue)
                CompressionSlider.Value = s.OutputCompression.Value;

            // Moderation
            for (int i = 0; i < ModerationPicker.Items.Count; i++)
            {
                if (ModerationPicker.Items[i] == (s.Moderation ?? "auto"))
                { ModerationPicker.SelectedIndex = i; break; }
            }

            // 恢复参考图
            RestoreReferenceImages(s.ReferenceImagePaths);
        }

        private void RestoreReferenceImages(List<string> paths)
        {
            ReferenceImages.Clear();
            UpdateReferenceImagesUI();

            if (paths is null || paths.Count == 0) return;

            foreach (var path in paths)
            {
                if (!File.Exists(path)) continue;
                bool isPasted = path.Contains(FileSystem.AppDataDirectory);
                ReferenceImages.Add(new ReferenceImageItem
                {
                    FilePath = path,
                    DisplayName = Path.GetFileName(path),
                    IsPasted = isPasted
                });
            }
            UpdateReferenceImagesUI();
        }

        private void UseImageAsReference(GenerationTask source)
        {
            if (string.IsNullOrEmpty(source.LocalImagePath) || !File.Exists(source.LocalImagePath))
                return;

            ReferenceImages.Add(new ReferenceImageItem
            {
                FilePath = source.LocalImagePath,
                DisplayName = Path.GetFileName(source.LocalImagePath),
                IsPasted = true
            });
            UpdateReferenceImagesUI();
        }

        private async Task DeleteTaskAsync(GenerationTask task)
        {
            // 收集该 task 引用的所有 blob 路径
            var taskBlobs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (!string.IsNullOrEmpty(task.LocalImagePath) && _blobService.IsBlobPath(task.LocalImagePath))
                taskBlobs.Add(task.LocalImagePath);
            if (!string.IsNullOrEmpty(task.LocalThumbPath) && _blobService.IsBlobPath(task.LocalThumbPath))
                taskBlobs.Add(task.LocalThumbPath);
            foreach (var refPath in task.Settings.ReferenceImagePaths ?? [])
            {
                if (_blobService.IsBlobPath(refPath))
                    taskBlobs.Add(refPath);
            }

            // 收集其他 task 引用的所有 blob 路径
            var referencedByOthers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var other in Tasks)
            {
                if (other.Id == task.Id) continue;
                if (!string.IsNullOrEmpty(other.LocalImagePath))
                    referencedByOthers.Add(other.LocalImagePath);
                if (!string.IsNullOrEmpty(other.LocalThumbPath))
                    referencedByOthers.Add(other.LocalThumbPath);
                foreach (var refPath in other.Settings.ReferenceImagePaths ?? [])
                    referencedByOthers.Add(refPath);
            }

            // 删除未被其他 task 引用的 blob
            foreach (var blob in taskBlobs)
            {
                if (!referencedByOthers.Contains(blob))
                    _blobService.DeleteBlob(blob);
            }

            AllTasks.Remove(task);
            Tasks.Remove(task);
            UpdateEmptyState();
            await _taskStorage.DeleteTaskAsync(task.Id);
        }

        private void OnProfileChanged(object sender, EventArgs e)
        {
            if (_isUpdatingProfilePicker) return;
            if (ProfilePicker.SelectedIndex < 0) return;

            var profiles = _profileService.GetAllProfiles();
            if (ProfilePicker.SelectedIndex < profiles.Count)
            {
                var selected = profiles[ProfilePicker.SelectedIndex];
                _ = _profileService.SetActiveProfileAsync(selected.Id);
            }
        }

        private async void OnManageProfileClicked(object sender, EventArgs e)
        {
            await Shell.Current.GoToAsync(nameof(ProfilePage));
        }

        private void OnOutputFormatChanged(object sender, EventArgs e)
        {
            var format = OutputFormatPicker.SelectedItem as string;
            CompressionSection.IsVisible = format == "jpeg";
        }

        private void OnCompressionChanged(object sender, ValueChangedEventArgs e)
        {
            CompressionValueLabel.Text = ((int)e.NewValue).ToString();
        }

        private void OnSizePickerChanged(object sender, EventArgs e)
        {
            int idx = SizePicker.SelectedIndex;
            bool isCustom = idx >= 0 && idx < ImageSize.AllSizes.Length &&
                            ImageSize.AllSizes[idx] == ImageSize.Custom;
            CustomSizeSection.IsVisible = isCustom;
        }

        /// <summary>
        /// 根据 Picker 选择解析实际的 size 字符串。
        /// 对于自定义尺寸，自动校正并显示提示。
        /// </summary>
        private string ResolveSelectedSize()
        {
            int idx = SizePicker.SelectedIndex;
            if (idx < 0 || idx >= ImageSize.AllSizes.Length)
                return ImageSize.Auto;

            string sizeValue = ImageSize.AllSizes[idx];

            if (sizeValue != ImageSize.Custom)
                return sizeValue;

            // 自定义尺寸处理
            if (!int.TryParse(CustomWidthEntry.Text?.Trim(), out int w) ||
                !int.TryParse(CustomHeightEntry.Text?.Trim(), out int h) ||
                w <= 0 || h <= 0)
            {
                _ = DisplayAlert("尺寸错误", "请输入有效的宽度和高度（正整数）", "确定");
                return "__error__";
            }

            var (isValid, result, error) = SizeValidator.ValidateAndCorrect(w, h);
            if (!isValid)
            {
                _ = DisplayAlert("尺寸错误", error ?? "尺寸无效", "确定");
                return "__error__";
            }

            // 如果尺寸被调整过，提示用户
            string original = $"{w}x{h}";
            if (result != original)
            {
                CustomSizeHint.Text = $"→{result}";
                CustomSizeHint.TextColor = Color.FromArgb("#FFA726");
            }
            else
            {
                CustomSizeHint.Text = "✓";
                CustomSizeHint.TextColor = Color.FromArgb("#4CAF50");
            }

            return result;
        }

        // ── 辅助 ──────────────────────────────────────────────────────────────

        private void UpdateEmptyState()
        {
            EmptyState.IsVisible = Tasks.Count == 0;
            TaskListView.IsVisible = Tasks.Count > 0;
        }

#if ANDROID
        private class AndroidReceiveContentListener : Java.Lang.Object, AndroidX.Core.View.IOnReceiveContentListener
        {
            private readonly MainPage _page;

            public AndroidReceiveContentListener(MainPage page)
            {
                _page = page;
            }

            public AndroidX.Core.View.ContentInfoCompat? OnReceiveContent(Android.Views.View view, AndroidX.Core.View.ContentInfoCompat payload)
            {
                var clipData = payload.Clip;
                bool hasImage = false;
                for (int i = 0; i < clipData.ItemCount; i++)
                {
                    var item = clipData.GetItemAt(i);
                    var uri = item.Uri;
                    if (uri != null)
                    {
                        var type = view.Context?.ContentResolver?.GetType(uri);
                        if (type != null && type.StartsWith("image/"))
                        {
                            hasImage = true;
                            break;
                        }
                    }
                }

                if (hasImage)
                {
                    _ = Task.Run(async () =>
                    {
                        try
                        {
                            for (int i = 0; i < clipData.ItemCount; i++)
                            {
                                var item = clipData.GetItemAt(i);
                                var uri = item.Uri;
                                if (uri != null)
                                {
                                    var resolver = view.Context?.ContentResolver;
                                    var type = resolver?.GetType(uri);
                                    if (type != null && type.StartsWith("image/"))
                                    {
                                        using var stream = resolver.OpenInputStream(uri);
                                        if (stream != null)
                                        {
                                            using var ms = new MemoryStream();
                                            await stream.CopyToAsync(ms);
                                            var bytes = ms.ToArray();
                                            await _page.Dispatcher.DispatchAsync(async () =>
                                            {
                                                await _page.AddPastedReferenceImageBytesAsync(bytes);
                                            });
                                        }
                                    }
                                }
                            }
                        }
                        catch (Exception ex)
                        {
                            System.Diagnostics.Debug.WriteLine($"Android paste listener error: {ex}");
                        }
                    });
                    return null;
                }
                return payload;
            }
        }
#endif

        // ── 抽屉 / 标签筛选 ──────────────────────────────────────────────────

        private void OnMenuClicked(object sender, EventArgs e) => OpenDrawer();
        private void OnDrawerMaskTapped(object? sender, TappedEventArgs e) => CloseDrawer();

        public void OpenDrawerFromTitleBar() => OpenDrawer();

        private async void OpenDrawer()
        {
            RefreshDrawerMenu();
            DrawerPanel.TranslationX = -280;
            DrawerMask.IsVisible = true;
            DrawerPanel.IsVisible = true;
            await Task.Yield();
            await DrawerPanel.TranslateTo(0, 0, 200, Easing.CubicOut);
        }

        private async void CloseDrawer()
        {
            await DrawerPanel.TranslateTo(-280, 0, 200, Easing.CubicIn);
            DrawerMask.IsVisible = false;
            DrawerPanel.IsVisible = false;
        }

        private void RefreshDrawerMenu()
        {
            DrawerMenuList.Children.Clear();
            DrawerMenuList.Children.Add(CreateMenuItem("", "设置", OnSettingsClicked));
            DrawerMenuList.Children.Add(CreateMenuItem("", "关于", OnAboutClicked));
        }

        private View CreateMenuItem(string icon, string label, Action action)
        {
            var border = new Border
            {
                BackgroundColor = Colors.Transparent,
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 28 },
                Stroke = Colors.Transparent,
                Padding = new Thickness(16, 12),
                Margin = new Thickness(0, 2)
            };
            var stack = new HorizontalStackLayout { Spacing = 16 };
            stack.Children.Add(new Label
            {
                Text = icon,
                FontFamily = "MaterialIcons",
                FontSize = 22,
                TextColor = Color.FromArgb("#E6E1E5"),
                VerticalOptions = LayoutOptions.Center
            });
            stack.Children.Add(new Label
            {
                Text = label,
                TextColor = Color.FromArgb("#E6E1E5"),
                FontSize = 14,
                VerticalOptions = LayoutOptions.Center
            });
            border.Content = stack;
            var tap = new TapGestureRecognizer();
            tap.Tapped += (_, _) => { CloseDrawer(); action(); };
            border.GestureRecognizers.Add(tap);
            return border;
        }

        private async void OnSettingsClicked()
        {
            var settingsPage = new ContentPage
            {
                Title = "设置",
                BackgroundColor = Color.FromArgb("#121212"),
                Content = CreateSettingsContent()
            };
            Shell.SetNavBarIsVisible(settingsPage, false);
            Shell.SetBackButtonBehavior(settingsPage, new BackButtonBehavior { IsVisible = false });
            await Navigation.PushAsync(settingsPage);
        }

        private View CreateSettingsContent()
        {
            var layout = new VerticalStackLayout
            {
                Padding = new Thickness(20, 24),
                Spacing = 16
            };

            var header = new Grid
            {
                ColumnDefinitions = new ColumnDefinitionCollection
                {
                    new ColumnDefinition { Width = GridLength.Auto },
                    new ColumnDefinition { Width = GridLength.Star }
                },
                Margin = new Thickness(0, 0, 0, 8)
            };
            var backBtn = new Label
            {
                Text = "",
                FontFamily = "MaterialIcons",
                FontSize = 24,
                TextColor = Color.FromArgb("#E6E1E5"),
                VerticalOptions = LayoutOptions.Center
            };
            var backTap = new TapGestureRecognizer();
            backTap.Tapped += (_, _) => Navigation.PopAsync();
            backBtn.GestureRecognizers.Add(backTap);
            header.Children.Add(backBtn);

            var title = new Label
            {
                Text = "设置",
                TextColor = Color.FromArgb("#E6E1E5"),
                FontSize = 20,
                FontAttributes = FontAttributes.Bold,
                VerticalOptions = LayoutOptions.Center,
                Margin = new Thickness(12, 0, 0, 0)
            };
            header.Children.Add(title);
            Grid.SetColumn(title, 1);
            layout.Children.Add(header);

            var divider = new BoxView
            {
                HeightRequest = 1,
                Color = Color.FromArgb("#49454F")
            };
            layout.Children.Add(divider);

            var clearPromptRow = new Grid
            {
                ColumnDefinitions = new ColumnDefinitionCollection
                {
                    new ColumnDefinition { Width = GridLength.Star },
                    new ColumnDefinition { Width = GridLength.Auto }
                },
                Padding = new Thickness(4, 8)
            };
            clearPromptRow.Children.Add(new Label
            {
                Text = "提交请求后清空输入",
                TextColor = Color.FromArgb("#E6E1E5"),
                FontSize = 15,
                VerticalOptions = LayoutOptions.Center
            });
            var clearSwitch = new Switch
            {
                IsToggled = Preferences.Get("ClearPromptAfterSubmit", true),
                OnColor = Color.FromArgb("#D0BCFF"),
                ThumbColor = Color.FromArgb("#E6E1E5"),
                VerticalOptions = LayoutOptions.Center
            };
            clearSwitch.Toggled += (_, e) =>
            {
                Preferences.Set("ClearPromptAfterSubmit", e.Value);
            };
            clearPromptRow.Children.Add(clearSwitch);
            Grid.SetColumn(clearSwitch, 1);
            layout.Children.Add(clearPromptRow);

            return layout;
        }
        private async void OnAboutClicked()
        {
            var layout = new VerticalStackLayout
            {
                Spacing = 12,
                Padding = new Thickness(24),
                HorizontalOptions = LayoutOptions.Center,
                VerticalOptions = LayoutOptions.Center
            };

            layout.Children.Add(new Image
            {
                Source = "appicon_titlebar.png",
                WidthRequest = 64,
                HeightRequest = 64,
                HorizontalOptions = LayoutOptions.Center
            });
            layout.Children.Add(new Label
            {
                Text = "imaGinaryPT",
                FontSize = 22,
                FontAttributes = FontAttributes.Bold,
                TextColor = Color.FromArgb("#E6E1E5"),
                HorizontalTextAlignment = TextAlignment.Center
            });
            layout.Children.Add(new Label
            {
                Text = $"版本 {AppInfo.VersionString} (Build {AppInfo.BuildString})",
                FontSize = 13,
                TextColor = Color.FromArgb("#CAC4D0"),
                HorizontalTextAlignment = TextAlignment.Center
            });
            layout.Children.Add(new BoxView
            {
                HeightRequest = 1,
                Color = Color.FromArgb("#49454F"),
                Margin = new Thickness(0, 4)
            });
            layout.Children.Add(new Label
            {
                Text = "AI 图像生成客户端",
                FontSize = 14,
                TextColor = Color.FromArgb("#CAC4D0"),
                HorizontalTextAlignment = TextAlignment.Center
            });
            layout.Children.Add(new Label
            {
                Text = "作者: Georges Zebit",
                FontSize = 14,
                TextColor = Color.FromArgb("#E6E1E5"),
                HorizontalTextAlignment = TextAlignment.Center
            });

            var linkLabel = new Label
            {
                Text = "GitHub: github.com/AraragiHoozuki/imaGinaryPT",
                FontSize = 13,
                TextColor = Color.FromArgb("#D0BCFF"),
                TextDecorations = TextDecorations.Underline,
                HorizontalTextAlignment = TextAlignment.Center
            };
            var linkTap = new TapGestureRecognizer();
            linkTap.Tapped += async (_, _) =>
            {
                try { await Launcher.OpenAsync("https://github.com/AraragiHoozuki/imaGinaryPT"); }
                catch { }
            };
            linkLabel.GestureRecognizers.Add(linkTap);
            layout.Children.Add(linkLabel);

            layout.Children.Add(new Label
            {
                Text = "基于 .NET MAUI 构建",
                FontSize = 12,
                TextColor = Color.FromArgb("#938F99"),
                HorizontalTextAlignment = TextAlignment.Center,
                Margin = new Thickness(0, 8, 0, 0)
            });

            var page = new ContentPage
            {
                BackgroundColor = Color.FromArgb("#121212"),
                Content = layout
            };
            Shell.SetNavBarIsVisible(page, false);
            Shell.SetBackButtonBehavior(page, new BackButtonBehavior { IsVisible = false });

            var closeTap = new TapGestureRecognizer();
            closeTap.Tapped += (_, _) => Navigation.PopAsync();
            layout.GestureRecognizers.Add(closeTap);

            await Navigation.PushAsync(page);
        }

        private async void OnFilterClicked(object? sender, TappedEventArgs e)
        {
            var tags = new HashSet<string> { "收藏" };
            foreach (var t in AllTasks)
                foreach (var tag in t.Tags)
                    tags.Add(tag);

            var options = new List<string> { "全部" };
            options.AddRange(tags);

            var result = await DisplayActionSheet("筛选分组", "取消", null, options.ToArray());
            if (result is null || result == "取消") return;

            _activeTagFilter = result == "全部" ? null : result;
            RefreshFilteredTasks();
        }

        private void RefreshFilteredTasks()
        {
            Tasks.Clear();
            var source = _activeTagFilter is null
                ? AllTasks
                : AllTasks.Where(t => t.Tags.Contains(_activeTagFilter)).ToList();
            foreach (var t in source)
                Tasks.Add(t);
            UpdateEmptyState();

            FilterIndicator.Text = _activeTagFilter ?? "全部";
        }
    }
}
