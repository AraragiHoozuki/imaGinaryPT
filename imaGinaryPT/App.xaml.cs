using Microsoft.Extensions.DependencyInjection;

namespace imaGinaryPT
{
    public partial class App : Application
    {
        public App()
        {
            InitializeComponent();
        }

        protected override Window CreateWindow(IActivationState? activationState)
        {
            var window = new Window(new AppShell());

#if WINDOWS
            var menuBtn = CreateTitleBarButton("");
            menuBtn.Clicked += (_, _) =>
            {
                if (Shell.Current?.CurrentPage is MainPage mp)
                    mp.OpenDrawerFromTitleBar();
            };

            var backBtn = CreateTitleBarButton("");
            backBtn.Clicked += (_, _) =>
            {
                if (Shell.Current?.Navigation.NavigationStack.Count > 1)
                    Shell.Current.GoToAsync("..");
            };

            var titleBar = new TitleBar
            {
                Title = "imaGinaryPT",
                ForegroundColor = Color.FromArgb("#E6E1E5"),
                BackgroundColor = Color.FromArgb("#1E1E1E"),
                LeadingContent = menuBtn
            };
            window.TitleBar = titleBar;

            window.Created += (_, _) =>
            {
                if (Shell.Current is not null)
                {
                    Shell.Current.Navigated += (_, _) =>
                    {
                        var isRoot = Shell.Current.Navigation.NavigationStack.Count <= 1;
                        titleBar.LeadingContent = isRoot ? menuBtn : backBtn;
                        titleBar.Title = isRoot
                            ? "imaGinaryPT"
                            : Shell.Current.CurrentPage?.Title ?? "imaGinaryPT";
                    };
                }
            };
#endif

            return window;
        }

#if WINDOWS
        private static Button CreateTitleBarButton(string icon)
        {
            return new Button
            {
                Text = icon,
                FontFamily = "MaterialIcons",
                FontSize = 18,
                TextColor = Color.FromArgb("#E6E1E5"),
                BackgroundColor = Colors.Transparent,
                Padding = new Thickness(0),
                WidthRequest = 36,
                HeightRequest = 36,
                CornerRadius = 18
            };
        }
#endif
    }
}
