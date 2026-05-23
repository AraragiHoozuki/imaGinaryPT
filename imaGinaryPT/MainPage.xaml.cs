using System.Collections.ObjectModel;
using System.IO.Compression;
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
        private bool _selectionMode;

        // ── 尺寸选择状态 ──────────────────────────────────────────────────────
        private int _selectedSizeGroup; // 0=auto, 1=1K, 2=2K, 3=4K, 4=自定义
        private int _selectedRatio;     // 0=1:1, 1=3:4, 2=4:3, 3=16:9, 4=9:16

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
                TaskListView.ItemsSource = null;
                foreach (var task in saved)
                {
                    Tasks.Add(task);
                }
                TaskListView.ItemsSource = Tasks;
                UpdateEmptyState();
            }
            catch
            {
            }
        }

        // ── Picker 初始化 ─────────────────────────────────────────────────────

        private void InitializePickers()
        {
            InitializeSizeSelector();

            QualityPicker.ItemsSource = ImageQuality.AllQualities;
            QualityPicker.SelectedIndex = 3; // high

            OutputFormatPicker.ItemsSource = new[] { "png", "jpeg" };
            OutputFormatPicker.SelectedIndex = 0;

            ModerationPicker.ItemsSource = new[] { "auto", "low" };
            ModerationPicker.SelectedIndex = 0;
        }

        private void InitializeSizeSelector()
        {
            RefreshSizeGroupButtons();
            UpdateSizeDisplayLabel();
        }

        private void OnSizePickerBtnClicked(object? sender, TappedEventArgs e)
        {
            RefreshSizeGroupButtons();
            RefreshSizeOptions();
            SizeDialogMask.IsVisible = true;
            SizeDialogPanel.IsVisible = true;
        }

        private void OnSizeDialogClose(object? sender, TappedEventArgs e)
        {
            SizeDialogMask.IsVisible = false;
            SizeDialogPanel.IsVisible = false;
        }

        private Border CreateSegmentButton(string text, bool selected)
        {
            var border = new Border
            {
                BackgroundColor = selected ? Color.FromArgb("#4F378B") : Colors.Transparent,
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 16 },
                Stroke = Colors.Transparent,
                Padding = new Thickness(14, 7),
                Margin = new Thickness(0, 0, 6, 4)
            };
            border.Content = new Label
            {
                Text = text,
                TextColor = selected ? Color.FromArgb("#E6E1E5") : Color.FromArgb("#CAC4D0"),
                FontSize = 13,
                HorizontalTextAlignment = TextAlignment.Center,
                VerticalTextAlignment = TextAlignment.Center
            };
            return border;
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
            foreach (var task in AllTasks)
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

            if (LockPromptSwitch.IsToggled)
                prompt = "Use the following text as the complete prompt. Do not rewrite it:\n" + prompt;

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
                                    task.SetThumbnailPath(thumbPath);
                                else if (File.Exists(localPath))
                                    task.SetThumbnailPath(localPath);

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
                        task.RawResponse = result.RawResponse;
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

        private void InsertImageReference(int index)
        {
            var text = $"图片{index}";
            var cursorPos = PromptEditor.CursorPosition;
            var current = PromptEditor.Text ?? "";
            PromptEditor.Text = current.Insert(cursorPos, text);
            PromptEditor.CursorPosition = cursorPos + text.Length;
        }

        public void UpdateReferenceImagesUI_Public() => UpdateReferenceImagesUI();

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
                var imgTap = new TapGestureRecognizer();
                var imgIndex = index + 1;
                imgTap.Tapped += (_, _) => InsertImageReference(imgIndex);
                img.GestureRecognizers.Add(imgTap);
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
                if (_selectionMode)
                {
                    task.IsSelected = !task.IsSelected;
                    UpdateSelectionCount();
                    return;
                }
                var page = new Pages.TaskDetailPage(task);
                await Navigation.PushAsync(page);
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
            if (ImageSize.ParseGroupAndRatio(s.Size, out int group, out int ratio))
            {
                _selectedSizeGroup = group;
                _selectedRatio = ratio;
            }
            else
            {
                _selectedSizeGroup = 0;
                _selectedRatio = 0;
            }
            RefreshSizeGroupButtons();
            UpdateSizeDisplayLabel();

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
            foreach (var other in AllTasks)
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

        // ── 批量选择 ─────────────────────────────────────────────────────────

        private void OnEnterSelectionModeClicked(object sender, EventArgs e)
        {
            EnterSelectionMode();
        }

        private void EnterSelectionMode()
        {
            _selectionMode = true;
            NormalTopBar.IsVisible = false;
            SelectionBar.IsVisible = true;
            UpdateSelectionCount();
        }

        private void ExitSelectionMode()
        {
            _selectionMode = false;
            foreach (var t in AllTasks)
                t.IsSelected = false;
            SelectionBar.IsVisible = false;
            NormalTopBar.IsVisible = true;
        }

        private void OnSelectionCancelClicked(object sender, EventArgs e)
        {
            ExitSelectionMode();
        }

        private void OnSelectAllClicked(object sender, EventArgs e)
        {
            bool allSelected = Tasks.All(t => t.IsSelected);
            foreach (var t in Tasks)
                t.IsSelected = !allSelected;
            UpdateSelectionCount();
        }

        private void UpdateSelectionCount()
        {
            int count = Tasks.Count(t => t.IsSelected);
            SelectionCountLabel.Text = $"已选 {count} 项";
        }

        private async void OnBatchDeleteClicked(object sender, EventArgs e)
        {
            var selected = Tasks.Where(t => t.IsSelected).ToList();
            if (selected.Count == 0)
            {
                await DisplayAlert("提示", "未选择任何任务", "确定");
                return;
            }

            bool confirm = await DisplayAlert("批量删除",
                $"确定删除选中的 {selected.Count} 个任务？此操作不可撤销。",
                "删除", "取消");
            if (!confirm) return;

            foreach (var task in selected)
                await DeleteTaskAsync(task);

            ExitSelectionMode();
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

        private void SelectSizeGroup(int group)
        {
            _selectedSizeGroup = group;
            if (group == 0) _selectedRatio = 0;
            RefreshSizeGroupButtons();
            RefreshSizeOptions();

            if (group == 0)
            {
                UpdateSizeDisplayLabel();
                OnSizeDialogClose(null, null!);
            }
        }

        private void SelectRatio(int ratio)
        {
            _selectedRatio = ratio;
            UpdateSizeDisplayLabel();
            OnSizeDialogClose(null, null!);
        }

        private void RefreshSizeGroupButtons()
        {
            SizeGroupRow.Children.Clear();
            for (int i = 0; i < ImageSize.GroupLabels.Length; i++)
            {
                var idx = i;
                var btn = CreateSegmentButton(ImageSize.GroupLabels[i], idx == _selectedSizeGroup);
                btn.GestureRecognizers.Add(new TapGestureRecognizer
                {
                    Command = new Command(() => SelectSizeGroup(idx))
                });
                SizeGroupRow.Children.Add(btn);
            }
        }

        private void RefreshSizeOptions()
        {
            SizeOptionsList.Children.Clear();

            if (_selectedSizeGroup == 0)
            {
                SizeOptionsList.Children.Add(new Label
                {
                    Text = "由模型自动决定尺寸",
                    TextColor = Color.FromArgb("#938F99"),
                    FontSize = 13, Margin = new Thickness(4, 4)
                });
                return;
            }

            if (_selectedSizeGroup == 4)
            {
                SizeOptionsList.Children.Add(new Label
                {
                    Text = "关闭对话框后在自定义输入框中填写",
                    TextColor = Color.FromArgb("#938F99"),
                    FontSize = 13, Margin = new Thickness(4, 4)
                });
                return;
            }

            for (int i = 0; i < ImageSize.RatioLabels.Length; i++)
            {
                var idx = i;
                var size = ImageSize.GetSize(_selectedSizeGroup, i);
                var label = $"{ImageSize.RatioLabels[i]}    {size.Replace("x", " × ")}";
                bool sel = i == _selectedRatio;

                var border = new Border
                {
                    BackgroundColor = sel ? Color.FromArgb("#4F378B") : Colors.Transparent,
                    StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 10 },
                    Stroke = Colors.Transparent,
                    Padding = new Thickness(14, 10)
                };
                border.Content = new Label
                {
                    Text = label,
                    TextColor = sel ? Color.FromArgb("#E6E1E5") : Color.FromArgb("#CAC4D0"),
                    FontSize = 14
                };
                border.GestureRecognizers.Add(new TapGestureRecognizer
                {
                    Command = new Command(() => SelectRatio(idx))
                });
                SizeOptionsList.Children.Add(border);
            }
        }

        private void UpdateSizeDisplayLabel()
        {
            if (_selectedSizeGroup == 0)
            {
                SizeDisplayLabel.Text = "auto";
            }
            else if (_selectedSizeGroup == 4)
            {
                SizeDisplayLabel.Text = "自定义";
            }
            else
            {
                var size = ImageSize.GetSize(_selectedSizeGroup, _selectedRatio);
                var groupName = ImageSize.GroupLabels[_selectedSizeGroup];
                SizeDisplayLabel.Text = $"{groupName} {ImageSize.RatioLabels[_selectedRatio]}  {size.Replace("x", "×")}";
            }
            CustomSizeSection.IsVisible = _selectedSizeGroup == 4;
        }

        /// <summary>
        /// 根据 Picker 选择解析实际的 size 字符串。
        /// 对于自定义尺寸，自动校正并显示提示。
        /// </summary>
        private string ResolveSelectedSize()
        {
            string sizeValue = ImageSize.GetSize(_selectedSizeGroup, _selectedRatio);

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
            DrawerMenuList.Children.Add(CreateMenuItem("", "导出数据", OnExportDataClicked));
            DrawerMenuList.Children.Add(CreateMenuItem("", "导入数据", OnImportDataClicked));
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

        private void OnExpandPromptClicked(object? sender, TappedEventArgs e)
        {
            PromptDialogEditor.Text = PromptEditor.Text ?? "";
            PromptDialogCharCount.Text = $"{PromptDialogEditor.Text.Length} / 4000";
            PromptDialogMask.IsVisible = true;
            PromptDialogPanel.IsVisible = true;
            PromptDialogEditor.Focus();
        }

        private void OnPromptDialogDone(object sender, EventArgs e)
        {
            PromptEditor.Text = PromptDialogEditor.Text;
            PromptDialogMask.IsVisible = false;
            PromptDialogPanel.IsVisible = false;
        }

        private void OnPromptDialogTextChanged(object? sender, TextChangedEventArgs e)
        {
            PromptDialogCharCount.Text = $"{e.NewTextValue?.Length ?? 0} / 4000";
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

        // ── 导出/导入 ─────────────────────────────────────────────────────────

        private async void OnExportDataClicked()
        {
            try
            {
                var appDir = FileSystem.AppDataDirectory;
                var tasksDir = Path.Combine(appDir, "tasks");
                var blobsDir = Path.Combine(appDir, "blobs");

                if (!Directory.Exists(tasksDir) || Directory.GetFiles(tasksDir).Length == 0)
                {
                    await DisplayAlert("提示", "没有可导出的数据", "确定");
                    return;
                }

                var tempPath = Path.Combine(Path.GetTempPath(), $"imaGinaryPT_export_{DateTime.Now:yyyyMMdd_HHmmss}.zip");

                await Task.Run(() =>
                {
                    using var zip = ZipFile.Open(tempPath, ZipArchiveMode.Create);
                    if (Directory.Exists(tasksDir))
                    {
                        foreach (var file in Directory.GetFiles(tasksDir))
                        {
                            zip.CreateEntryFromFile(file, $"tasks/{Path.GetFileName(file)}", CompressionLevel.SmallestSize);
                        }
                    }
                    if (Directory.Exists(blobsDir))
                    {
                        foreach (var file in Directory.GetFiles(blobsDir))
                        {
                            zip.CreateEntryFromFile(file, $"blobs/{Path.GetFileName(file)}", CompressionLevel.SmallestSize);
                        }
                    }
                });

                await SaveExportZipAsync(tempPath);
            }
            catch (Exception ex)
            {
                await DisplayAlert("导出失败", ex.Message, "确定");
            }
        }

        private async Task SaveExportZipAsync(string tempPath)
        {
#if WINDOWS
            var picker = new Windows.Storage.Pickers.FileSavePicker();
            picker.SuggestedStartLocation = Windows.Storage.Pickers.PickerLocationId.DocumentsLibrary;
            picker.FileTypeChoices.Add("ZIP 压缩包", new List<string> { ".zip" });
            picker.SuggestedFileName = Path.GetFileName(tempPath);

            var hwnd = ((MauiWinUIWindow)App.Current!.Windows[0].Handler.PlatformView!).WindowHandle;
            WinRT.Interop.InitializeWithWindow.Initialize(picker, hwnd);

            var file = await picker.PickSaveFileAsync();
            if (file is not null)
            {
                using var stream = await file.OpenStreamForWriteAsync();
                stream.SetLength(0);
                using var source = File.OpenRead(tempPath);
                await source.CopyToAsync(stream);
                await DisplayAlert("导出完成", $"已保存到 {file.Path}", "确定");
            }
            File.Delete(tempPath);
#elif ANDROID
            var downloadsDir = Android.OS.Environment.GetExternalStoragePublicDirectory(
                Android.OS.Environment.DirectoryDownloads)!.AbsolutePath;
            var destPath = Path.Combine(downloadsDir, Path.GetFileName(tempPath));
            File.Move(tempPath, destPath, overwrite: true);
            await DisplayAlert("导出完成", $"已保存到 Downloads/{Path.GetFileName(destPath)}", "确定");
#endif
        }

        private async void OnImportDataClicked()
        {
            try
            {
                var result = await FilePicker.PickAsync(new PickOptions
                {
                    PickerTitle = "选择数据包",
                    FileTypes = new FilePickerFileType(new Dictionary<DevicePlatform, IEnumerable<string>>
                    {
                        { DevicePlatform.Android, new[] { "application/zip" } },
                        { DevicePlatform.WinUI, new[] { ".zip" } }
                    })
                });
                if (result is null) return;

                using var zip = ZipFile.OpenRead(result.FullPath);
                bool hasValidTasks = zip.Entries.Any(e =>
                    e.FullName.StartsWith("tasks/", StringComparison.OrdinalIgnoreCase) &&
                    e.FullName.EndsWith(".json", StringComparison.OrdinalIgnoreCase) &&
                    e.FullName.Length > "tasks/".Length);

                if (!hasValidTasks)
                {
                    await DisplayAlert("数据格式错误", "压缩包中未找到有效的任务数据", "确定");
                    return;
                }

                bool confirm = await DisplayAlert("导入数据", "将合并导入的数据到当前数据中，同名文件将被覆盖。是否继续？", "导入", "取消");
                if (!confirm) return;

                var appDir = FileSystem.AppDataDirectory;
                var tasksDir = Path.Combine(appDir, "tasks");
                var blobsDir = Path.Combine(appDir, "blobs");
                Directory.CreateDirectory(tasksDir);
                Directory.CreateDirectory(blobsDir);

                await Task.Run(() =>
                {
                    foreach (var entry in zip.Entries)
                    {
                        if (entry.FullName.StartsWith("tasks/") && entry.FullName.Length > "tasks/".Length)
                        {
                            var dest = Path.Combine(tasksDir, Path.GetFileName(entry.FullName));
                            entry.ExtractToFile(dest, overwrite: true);
                        }
                        else if (entry.FullName.StartsWith("blobs/") && entry.FullName.Length > "blobs/".Length)
                        {
                            var dest = Path.Combine(blobsDir, Path.GetFileName(entry.FullName));
                            entry.ExtractToFile(dest, overwrite: true);
                        }
                    }

                    FixImportedTaskPaths(tasksDir, blobsDir);
                });

                AllTasks.Clear();
                Tasks.Clear();
                _tasksLoaded = false;
                _tasksLoaded = true;
                await LoadPersistedTasksAsync();
                await DisplayAlert("导入完成", "数据已成功导入", "确定");
            }
            catch (Exception ex)
            {
                await DisplayAlert("导入失败", ex.Message, "确定");
            }
        }

        private static void FixImportedTaskPaths(string tasksDir, string blobsDir)
        {
            foreach (var file in Directory.GetFiles(tasksDir, "*.json"))
            {
                try
                {
                    var json = File.ReadAllText(file);
                    bool changed = false;
                    var lines = json.Split('\n');
                    for (int i = 0; i < lines.Length; i++)
                    {
                        if (lines[i].Contains("\"local_image_path\"") || lines[i].Contains("\"local_thumb_path\""))
                        {
                            var match = System.Text.RegularExpressions.Regex.Match(
                                lines[i], @"""[^""]*[/\\]blobs[/\\]([^""]+)""");
                            if (match.Success)
                            {
                                var fileName = match.Groups[1].Value;
                                var newPath = Path.Combine(blobsDir, fileName).Replace("\\", "/");
                                var key = lines[i].Contains("local_image_path") ? "local_image_path" : "local_thumb_path";
                                var comma = lines[i].TrimEnd().EndsWith(",") ? "," : "";
                                lines[i] = $"  \"{key}\": \"{newPath.Replace("\"", "\\\"")}\"{comma}";
                                changed = true;
                            }
                        }
                    }
                    if (changed)
                        File.WriteAllText(file, string.Join('\n', lines));
                }
                catch { }
            }
        }

        private const string NoTagFilter = "__no_tag__";

        private async void OnFilterClicked(object? sender, TappedEventArgs e)
        {
            var tagCounts = new Dictionary<string, int>();
            int noTagCount = 0;

            foreach (var t in AllTasks)
            {
                if (t.Tags.Count == 0)
                {
                    noTagCount++;
                }
                foreach (var tag in t.Tags)
                {
                    tagCounts.TryGetValue(tag, out int c);
                    tagCounts[tag] = c + 1;
                }
            }

            var options = new List<string> { $"全部 ({AllTasks.Count})" };

            // 无tag和收藏始终排前面
            options.Add($"无标签 ({noTagCount})");
            if (tagCounts.TryGetValue("收藏", out int favCount))
                options.Add($"收藏 ({favCount})");

            // 其余按数量降序
            var rest = tagCounts
                .Where(kv => kv.Key != "收藏")
                .OrderByDescending(kv => kv.Value)
                .Select(kv => $"{kv.Key} ({kv.Value})");
            options.AddRange(rest);

            var result = await DisplayActionSheet("筛选分组", "取消", null, options.ToArray());
            if (result is null || result == "取消") return;

            if (result.StartsWith("全部"))
                _activeTagFilter = null;
            else if (result.StartsWith("无标签"))
                _activeTagFilter = NoTagFilter;
            else
                _activeTagFilter = result.Substring(0, result.LastIndexOf(" ("));

            RefreshFilteredTasks();
        }

        private void RefreshFilteredTasks()
        {
            TaskListView.ItemsSource = null;
            Tasks.Clear();
            IEnumerable<GenerationTask> source;
            if (_activeTagFilter is null)
                source = AllTasks;
            else if (_activeTagFilter == NoTagFilter)
                source = AllTasks.Where(t => t.Tags.Count == 0);
            else
                source = AllTasks.Where(t => t.Tags.Contains(_activeTagFilter));

            foreach (var t in source)
                Tasks.Add(t);
            TaskListView.ItemsSource = Tasks;
            UpdateEmptyState();

            if (_activeTagFilter is null)
                FilterIndicator.Text = "全部";
            else if (_activeTagFilter == NoTagFilter)
                FilterIndicator.Text = "无标签";
            else
                FilterIndicator.Text = _activeTagFilter;
        }
    }
}
