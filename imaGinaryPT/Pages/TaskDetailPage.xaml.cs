using imaGinaryPT.Models;
using imaGinaryPT.Services;

namespace imaGinaryPT.Pages
{
    [QueryProperty(nameof(Task), "Task")]
    public partial class TaskDetailPage : ContentPage
    {
        private GenerationTask? _task;
        private bool _loaded;

        public GenerationTask? Task
        {
            get => _task;
            set
            {
                _task = value;
                TryLoad();
            }
        }

        public TaskDetailPage()
        {
            InitializeComponent();
        }

        public TaskDetailPage(GenerationTask task) : this()
        {
            _task = task;
            TryLoad();
        }

        private void TryLoad()
        {
            if (_task is not null && !_loaded)
            {
                _loaded = true;
                LoadTaskDetails();
            }
        }

        private void LoadTaskDetails()
        {
            if (_task is null) return;

            PromptLabel.Text = _task.Prompt;

            if (!string.IsNullOrWhiteSpace(_task.RevisedPrompt))
            {
                RevisedPromptDivider.IsVisible = true;
                RevisedPromptTitle.IsVisible = true;
                RevisedPromptLabel.IsVisible = true;
                RevisedPromptLabel.Text = _task.RevisedPrompt;
            }

            if (_task.Status == Models.TaskStatus.Success)
            {
                ImageSource? imageSource = null;
                if (!string.IsNullOrEmpty(_task.LocalImagePath) && File.Exists(_task.LocalImagePath))
                    imageSource = ImageSource.FromFile(_task.LocalImagePath);
                else if (_task.ThumbnailSource is not null)
                    imageSource = _task.ThumbnailSource;

                if (imageSource is not null)
                {
                    ResultImage.Source = imageSource;
                    ImageFrame.IsVisible = true;
#if WINDOWS
                    SetupWindowsContextMenu(ImageFrame, _task.LocalImagePath!);
#endif
                }

                ActionButtons.IsVisible = true;
                CopyUrlBtn.IsVisible = !string.IsNullOrEmpty(_task.ImageUrl);
                UseAsRefBtn.IsVisible = !string.IsNullOrEmpty(_task.LocalImagePath) && File.Exists(_task.LocalImagePath);
            }

            if (_task.Status == Models.TaskStatus.Failed)
            {
                ErrorFrame.IsVisible = true;
                ErrorLabel.Text = _task.ErrorMessage ?? "未知错误";
            }

            // 请求参数
            var s = _task.Settings;
            DetailStartTime.Text = _task.StartTime.ToString("yyyy-MM-dd HH:mm:ss");
            DetailProfile.Text = s.ProfileName;
            DetailApiUrl.Text = !string.IsNullOrEmpty(s.ApiBaseUrl) ? s.ApiBaseUrl : GetProfileApiUrl(s.ProfileName);
            DetailEndpoint.Text = !string.IsNullOrEmpty(s.Endpoint) ? s.Endpoint : "-";
            DetailModel.Text = s.Model;
            DetailResponseFormat.Text = s.ResponseFormat;
            DetailSize.Text = s.Size;
            DetailQuality.Text = s.Quality;
            DetailOutputFormat.Text = s.OutputFormat;
            if (s.OutputCompression.HasValue)
                DetailOutputFormat.Text += $" (压缩: {s.OutputCompression})";
            DetailModeration.Text = s.Moderation ?? "auto";

            // 分辨率
            if (_task.HasResolution)
                ResolutionLabel.Text = $"{_task.ImageWidth}×{_task.ImageHeight}";
            else
                ResolutionLabel.IsVisible = false;

            var statusText = _task.StatusText;
            if (_task.EndTime.HasValue)
                statusText += $"  ({_task.ElapsedDisplay})";
            DetailStatus.Text = statusText;
            DetailStatus.TextColor = _task.StatusColor;

            // URL
            if (!string.IsNullOrEmpty(_task.ImageUrl))
            {
                UrlFrame.IsVisible = true;
                UrlLabel.Text = _task.ImageUrl;
            }

            LoadReferenceImages();
            LoadTags();
        }

        private static readonly string[] BuiltInTags = ["收藏"];

        private void LoadTags()
        {
            if (_task is null) return;
            RefreshTagChips();
            RefreshSuggestedTags();
        }

        private void RefreshTagChips()
        {
            CurrentTagsContainer.Children.Clear();
            foreach (var tag in _task!.Tags)
            {
                var chip = CreateTagChip(tag, true);
                CurrentTagsContainer.Children.Add(chip);
            }
        }

        private void RefreshSuggestedTags()
        {
            SuggestedTagsContainer.Children.Clear();
            var allTags = GetAllKnownTags();
            var available = allTags.Where(t => !_task!.Tags.Contains(t)).ToList();
            foreach (var tag in available)
            {
                var chip = CreateTagChip(tag, false);
                SuggestedTagsContainer.Children.Add(chip);
            }
        }

        private Border CreateTagChip(string tag, bool removable)
        {
            var border = new Border
            {
                BackgroundColor = removable ? Color.FromArgb("#2C2C2C") : Color.FromArgb("#1E1E1E"),
                StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 8 },
                Stroke = Color.FromArgb("#49454F"),
                StrokeThickness = 1,
                Padding = new Thickness(10, 6),
                Margin = new Thickness(0, 0, 6, 6)
            };

            var layout = new HorizontalStackLayout { Spacing = 6 };
            layout.Children.Add(new Label
            {
                Text = tag,
                TextColor = removable ? Color.FromArgb("#E6E1E5") : Color.FromArgb("#CAC4D0"),
                FontSize = 12,
                VerticalOptions = LayoutOptions.Center
            });

            if (removable)
            {
                var removeLabel = new Label
                {
                    Text = "✕",
                    TextColor = Color.FromArgb("#938F99"),
                    FontSize = 10,
                    VerticalOptions = LayoutOptions.Center
                };
                var tap = new TapGestureRecognizer();
                tap.Tapped += (_, _) => RemoveTag(tag);
                removeLabel.GestureRecognizers.Add(tap);
                layout.Children.Add(removeLabel);
            }
            else
            {
                var tap = new TapGestureRecognizer();
                tap.Tapped += (_, _) => AddTag(tag);
                border.GestureRecognizers.Add(tap);
            }

            border.Content = layout;
            return border;
        }

        private void OnAddTagClicked(object? sender, EventArgs e)
        {
            var text = TagEntry.Text?.Trim();
            if (string.IsNullOrEmpty(text)) return;
            AddTag(text);
            TagEntry.Text = string.Empty;
        }

        private void AddTag(string tag)
        {
            if (_task is null || _task.Tags.Contains(tag)) return;
            _task.Tags.Add(tag);
            SaveTagsAndNotify();
            RefreshTagChips();
            RefreshSuggestedTags();
        }

        private void RemoveTag(string tag)
        {
            if (_task is null) return;
            _task.Tags.Remove(tag);
            SaveTagsAndNotify();
            RefreshTagChips();
            RefreshSuggestedTags();
        }

        private void SaveTagsAndNotify()
        {
            if (_task is null) return;
            var storage = Handler?.MauiContext?.Services.GetService<ITaskStorageService>();
            if (storage is not null)
                _ = storage.SaveTaskAsync(_task);
            TaskActionBus.NotifyTagsChanged(_task);
        }

        private List<string> GetAllKnownTags()
        {
            var tags = new HashSet<string>(BuiltInTags);
            var allTasks = MainPage.Instance?.AllTasks;
            if (allTasks is not null)
            {
                foreach (var t in allTasks)
                    foreach (var tag in t.Tags)
                        tags.Add(tag);
            }
            return tags.ToList();
        }

        private string GetProfileApiUrl(string profileName)
        {
            var profileService = Handler?.MauiContext?.Services.GetService<Services.IProfileService>();
            if (profileService is null) return "-";
            var profile = profileService.GetAllProfiles()
                .FirstOrDefault(p => p.Name == profileName);
            return profile?.ApiBaseUrl ?? "-";
        }

        private void LoadReferenceImages()
        {
            if (_task is null) return;
            var paths = _task.Settings.ReferenceImagePaths;
            if (paths is null || paths.Count == 0) return;

            var validPaths = paths.Where(File.Exists).ToList();
            if (validPaths.Count == 0) return;

            RefImagesSection.IsVisible = true;
            foreach (var file in validPaths)
            {
                var border = new Border
                {
                    StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 8 },
                    Stroke = Colors.Transparent,
                    Padding = 0,
                    WidthRequest = 80,
                    HeightRequest = 80,
                    Margin = new Thickness(0, 0, 8, 8)
                };
                var img = new Image
                {
                    Source = ImageSource.FromFile(file),
                    Aspect = Aspect.AspectFill
                };
                border.Content = img;

                var tap = new TapGestureRecognizer();
                tap.Tapped += (_, _) => _ = OpenImageViewerAsync(file);
                border.GestureRecognizers.Add(tap);

#if WINDOWS
                SetupWindowsContextMenu(border, file);
#endif

                RefImagesContainer.Children.Add(border);
            }
        }

        private void OnImageTapped(object? sender, TappedEventArgs e)
        {
            if (_task is null) return;
            var path = _task.LocalImagePath;
            if (!string.IsNullOrEmpty(path) && File.Exists(path))
                _ = OpenImageViewerAsync(path);
        }

        private async Task OpenImageViewerAsync(string imagePath)
        {
            await Shell.Current.GoToAsync(nameof(ImageViewerPage), new Dictionary<string, object>
            {
                ["ImagePath"] = imagePath
            });
        }

        private async void OnRegenerateClicked(object? sender, EventArgs e)
        {
            if (_task is null) return;
            TaskActionBus.RequestRegenerate(_task);
            await Shell.Current.GoToAsync("..");
        }

        private async void OnReuseConfigClicked(object? sender, EventArgs e)
        {
            if (_task is null) return;
            TaskActionBus.RequestReuseConfig(_task);
            await Shell.Current.GoToAsync("..");
        }

        private async void OnUseAsReferenceClicked(object? sender, EventArgs e)
        {
            if (_task is null) return;
            if (string.IsNullOrEmpty(_task.LocalImagePath) || !File.Exists(_task.LocalImagePath))
            {
                await DisplayAlert("提示", "本地图片不存在", "确定");
                return;
            }
            TaskActionBus.RequestUseAsReference(_task);
            await Shell.Current.GoToAsync("..");
        }

        private async void OnDeleteRecordClicked(object? sender, EventArgs e)
        {
            if (_task is null) return;
            bool confirm = await DisplayAlert("删除确认",
                $"确定删除此任务记录？\n\n{_task.PromptPreview}", "删除", "取消");
            if (!confirm) return;

            TaskActionBus.RequestDelete(_task);
            await Shell.Current.GoToAsync("..");
        }

        private async void OnShareClicked(object? sender, EventArgs e)
        {
            if (_task is null) return;
            string? filePath = _task.LocalImagePath;
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath))
            {
                await DisplayAlert("提示", "没有可分享的本地图片", "确定");
                return;
            }

            try
            {
#if ANDROID || IOS || MACCATALYST
                await ShareFileAsync(filePath);
#elif WINDOWS
                await SaveAsAsync(filePath);
#else
                await ShareFileAsync(filePath);
#endif
            }
            catch (Exception ex)
            {
                await DisplayAlert("操作失败", ex.Message, "确定");
            }
        }

        private async Task ShareFileAsync(string filePath)
        {
            string ext = Path.GetExtension(filePath).ToLowerInvariant();
            string mimeType = ext switch
            {
                ".jpg" or ".jpeg" => "image/jpeg",
                ".webp" => "image/webp",
                _ => "image/png"
            };
            await Share.Default.RequestAsync(new ShareFileRequest
            {
                Title = "分享生成的图片",
                File = new ShareFile(filePath, mimeType)
            });
        }

        private async Task SaveAsAsync(string sourceFilePath)
        {
#if WINDOWS
            var hwnd = ((MauiWinUIWindow)App.Current!.Windows[0].Handler!.PlatformView!).WindowHandle;
            var picker = new Windows.Storage.Pickers.FileSavePicker();
            WinRT.Interop.InitializeWithWindow.Initialize(picker, hwnd);

            string ext = Path.GetExtension(sourceFilePath).ToLowerInvariant();
            picker.SuggestedStartLocation = Windows.Storage.Pickers.PickerLocationId.PicturesLibrary;
            picker.SuggestedFileName = $"imaGinaryPT_{DateTime.Now:yyyyMMdd_HHmmss}";

            if (ext == ".jpg" || ext == ".jpeg")
                picker.FileTypeChoices.Add("JPEG", new List<string> { ".jpg", ".jpeg" });
            else if (ext == ".webp")
                picker.FileTypeChoices.Add("WebP", new List<string> { ".webp" });
            else
                picker.FileTypeChoices.Add("PNG", new List<string> { ".png" });

            var file = await picker.PickSaveFileAsync();
            if (file is null) return;

            byte[] data = await File.ReadAllBytesAsync(sourceFilePath);
            await File.WriteAllBytesAsync(file.Path, data);
            await DisplayAlert("保存成功", $"图片已保存到:\n{file.Path}", "确定");
#else
            string ext = Path.GetExtension(sourceFilePath);
            string fileName = $"imaGinaryPT_{DateTime.Now:yyyyMMdd_HHmmss}{ext}";
            string picturesDir = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
            if (string.IsNullOrEmpty(picturesDir))
                picturesDir = FileSystem.AppDataDirectory;

            string destPath = Path.Combine(picturesDir, fileName);
            byte[] fallbackData = await File.ReadAllBytesAsync(sourceFilePath);
            await File.WriteAllBytesAsync(destPath, fallbackData);
            await DisplayAlert("保存成功", $"图片已保存到:\n{destPath}", "确定");
#endif
        }

        private async void OnCopyUrlClicked(object? sender, EventArgs e)
        {
            if (!string.IsNullOrEmpty(_task?.ImageUrl))
            {
                await Clipboard.SetTextAsync(_task.ImageUrl);
                await DisplayAlert("已复制", "图片链接已复制到剪贴板", "确定");
            }
        }

        private async void OnCopyPromptClicked(object? sender, TappedEventArgs e)
        {
            if (!string.IsNullOrEmpty(_task?.Prompt))
            {
                await Clipboard.SetTextAsync(_task.Prompt);
                ShowToast("提示词已复制");
            }
        }

        private async void OnErrorLabelTapped(object? sender, TappedEventArgs e)
        {
            if (_task is null) return;
            var content = _task.RawResponse ?? _task.ErrorMessage ?? "无响应内容";
            await DisplayAlert("完整响应", content, "关闭");
        }

        private async void ShowToast(string message)
        {
            ToastLabel.Text = message;
            ToastView.IsVisible = true;
            await ToastView.FadeTo(1, 200);
            await System.Threading.Tasks.Task.Delay(1500);
            await ToastView.FadeTo(0, 300);
            ToastView.IsVisible = false;
        }

        // ── 图片右键菜单 (Windows only) ──────────────────────────────────────

#if WINDOWS
        private void SetupWindowsContextMenu(View view, string filePath)
        {
            var flyout = new MenuFlyout();
            flyout.Add(new MenuFlyoutItem { Text = "复制", Command = new Command(() => CopyImageToClipboard(filePath)) });
            flyout.Add(new MenuFlyoutItem { Text = "保存", Command = new Command(async () => await SaveAsAsync(filePath)) });
            flyout.Add(new MenuFlyoutItem { Text = "加入参考图", Command = new Command(() => AddToReference(filePath)) });
            FlyoutBase.SetContextFlyout(view, flyout);
        }
#endif


        private void CopyImageToClipboard(string filePath)
        {
#if WINDOWS
            try
            {
                var dataPackage = new Windows.ApplicationModel.DataTransfer.DataPackage();
                var storageFile = Windows.Storage.StorageFile.GetFileFromPathAsync(filePath).AsTask().Result;
                dataPackage.SetStorageItems(new[] { storageFile });
                Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(dataPackage);
            }
            catch { }
#else
            _ = Clipboard.SetTextAsync(filePath);
#endif
        }

        private void AddToReference(string filePath)
        {
            if (MainPage.Instance is null) return;
            MainPage.Instance.ReferenceImages.Add(new Models.ReferenceImageItem
            {
                FilePath = filePath,
                DisplayName = Path.GetFileName(filePath),
                IsPasted = filePath.Contains(FileSystem.AppDataDirectory)
            });
            MainPage.Instance.UpdateReferenceImagesUI_Public();
        }
    }
}

