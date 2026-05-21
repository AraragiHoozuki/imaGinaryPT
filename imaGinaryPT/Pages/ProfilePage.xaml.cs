using imaGinaryPT.Models;
using imaGinaryPT.Services;

namespace imaGinaryPT.Pages
{
    public partial class ProfilePage : ContentPage
    {
        private readonly IProfileService _profileService;

        public ProfilePage(IProfileService profileService)
        {
            InitializeComponent();
            _profileService = profileService;

            _profileService.ProfilesChanged += (_, _) =>
                MainThread.BeginInvokeOnMainThread(RefreshList);
            _profileService.ActiveProfileChanged += (_, _) =>
                MainThread.BeginInvokeOnMainThread(RefreshList);
        }

        protected override void OnAppearing()
        {
            base.OnAppearing();
            RefreshList();
        }

        private void RefreshList()
        {
            var profiles = _profileService.GetAllProfiles();
            var activeId = _profileService.ActiveProfile?.Id;

            var items = profiles.Select(p => new ProfileDisplayItem
            {
                Profile = p,
                IsActive = p.Id == activeId
            }).ToList();

            ProfileListView.ItemsSource = items;
        }

        private async void OnAddProfileClicked(object sender, EventArgs e)
        {
            await Shell.Current.GoToAsync(nameof(ProfileEditPage));
        }

        private async void OnEditProfileClicked(object sender, EventArgs e)
        {
            if (sender is Button btn && btn.BindingContext is ProfileDisplayItem item)
            {
                await Shell.Current.GoToAsync($"{nameof(ProfileEditPage)}?ProfileId={item.Profile.Id}");
            }
        }

        private async void OnDeleteProfileClicked(object sender, EventArgs e)
        {
            if (sender is Button btn && btn.BindingContext is ProfileDisplayItem item)
            {
                bool confirm = await DisplayAlert(
                    "删除确认",
                    $"确定要删除 Profile \"{item.Profile.Name}\" 吗？",
                    "删除", "取消");

                if (confirm)
                {
                    await _profileService.DeleteProfileAsync(item.Profile.Id);
                }
            }
        }

        private async void OnProfileSelected(object sender, SelectionChangedEventArgs e)
        {
            if (e.CurrentSelection.FirstOrDefault() is ProfileDisplayItem item)
            {
                ProfileListView.SelectedItem = null;
                if (!item.IsActive)
                {
                    await _profileService.SetActiveProfileAsync(item.Profile.Id);
                }
            }
        }
    }

    /// <summary>
    /// Profile 列表项的显示包装
    /// </summary>
    public class ProfileDisplayItem
    {
        public ApiProfile Profile { get; set; } = new();
        public bool IsActive { get; set; }
        public Color ActiveColor => IsActive ? Color.FromArgb("#4CAF50") : Color.FromArgb("#404060");
        public string ActiveText => IsActive ? "● 当前使用" : "";
    }
}
