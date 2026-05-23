using imaGinaryPT.Models;
using imaGinaryPT.Services;

namespace imaGinaryPT.Pages
{
    [QueryProperty(nameof(ProfileId), "ProfileId")]
    public partial class ProfileEditPage : ContentPage
    {
        private readonly IProfileService _profileService;
        private ApiProfile _profile = new();
        private bool _isNew = true;
        private bool _loaded;

        private static readonly string[] ResponseFormats = ["url", "b64_json"];
        private static readonly string[] ApiFormats = ["gpt-image", "grok-imagine"];

        /// <summary>
        /// 通过 Profile ID 传递要编辑的 Profile。
        /// 为空表示新建。
        /// </summary>
        public string? ProfileId
        {
            get => null;
            set
            {
                if (!string.IsNullOrEmpty(value))
                {
                    var existing = _profileService.GetAllProfiles()
                        .FirstOrDefault(p => p.Id == value);
                    if (existing is not null)
                    {
                        _profile = existing.Clone();
                        _isNew = false;
                    }
                }

                if (_loaded)
                    LoadFormData();
            }
        }

        public ProfileEditPage(IProfileService profileService)
        {
            InitializeComponent();
            _profileService = profileService;

            ResponseFormatPicker.ItemsSource = ResponseFormats;
            ResponseFormatPicker.SelectedIndex = 0;
            ApiFormatPicker.ItemsSource = ApiFormats;
            ApiFormatPicker.SelectedIndex = 0;
            _loaded = true;
        }

        protected override void OnAppearing()
        {
            base.OnAppearing();
            LoadFormData();
        }

        private void LoadFormData()
        {
            Title = _isNew ? "新建 Profile" : $"编辑 {_profile.Name}";

            NameEntry.Text = _profile.Name;
            BaseUrlEntry.Text = _profile.ApiBaseUrl;
            ApiKeyEntry.Text = _profile.ApiKey;
            ModelEntry.Text = _profile.Model;
            TimeoutEntry.Text = _profile.TimeoutSeconds.ToString();
            NotesEditor.Text = _profile.Notes ?? string.Empty;

            // 设置 ResponseFormat Picker
            var idx = Array.IndexOf(ResponseFormats, _profile.ResponseFormat);
            ResponseFormatPicker.SelectedIndex = idx >= 0 ? idx : 0;

            // 设置 ApiFormat Picker
            var fmtIdx = Array.IndexOf(ApiFormats, _profile.ApiFormat);
            ApiFormatPicker.SelectedIndex = fmtIdx >= 0 ? fmtIdx : 0;
        }

        private async void OnSaveClicked(object sender, EventArgs e)
        {
            // 验证必填字段
            var name = NameEntry.Text?.Trim();
            var baseUrl = BaseUrlEntry.Text?.Trim();
            var apiKey = ApiKeyEntry.Text?.Trim();

            if (string.IsNullOrWhiteSpace(name))
            {
                await DisplayAlert("提示", "请输入配置名称", "确定");
                NameEntry.Focus();
                return;
            }

            if (string.IsNullOrWhiteSpace(baseUrl))
            {
                await DisplayAlert("提示", "请输入 API Base URL", "确定");
                BaseUrlEntry.Focus();
                return;
            }

            if (string.IsNullOrWhiteSpace(apiKey))
            {
                await DisplayAlert("提示", "请输入 API Key", "确定");
                ApiKeyEntry.Focus();
                return;
            }

            // 更新 Profile 对象
            _profile.Name = name;
            _profile.ApiBaseUrl = baseUrl;
            _profile.ApiKey = apiKey;
            _profile.Model = ModelEntry.Text?.Trim() ?? "gpt-image-2";
            _profile.ApiFormat = ApiFormatPicker.SelectedItem as string ?? "gpt-image";
            _profile.ResponseFormat = ResponseFormatPicker.SelectedItem as string ?? "url";
            _profile.TimeoutSeconds = int.TryParse(TimeoutEntry.Text?.Trim(), out int timeout) && timeout > 0
                ? timeout : 600;
            _profile.Notes = string.IsNullOrWhiteSpace(NotesEditor.Text) ? null : NotesEditor.Text.Trim();

            if (_isNew)
            {
                var added = await _profileService.AddProfileAsync(_profile);
                await _profileService.SetActiveProfileAsync(added.Id);
            }
            else
            {
                await _profileService.UpdateProfileAsync(_profile);
            }

            await Shell.Current.GoToAsync("..");
        }
    }
}
