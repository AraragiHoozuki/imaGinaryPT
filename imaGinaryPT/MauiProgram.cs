using Microsoft.Extensions.Logging;
using imaGinaryPT.Services;
using imaGinaryPT.Pages;

namespace imaGinaryPT
{
    public static class MauiProgram
    {
        public static MauiApp CreateMauiApp()
        {
            var builder = MauiApp.CreateBuilder();
            builder
                .UseMauiApp<App>()
                .ConfigureFonts(fonts =>
                {
                    fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
                    fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
                    fonts.AddFont("MaterialSymbolsRounded.ttf", "MaterialIcons");
                })
                .ConfigureMauiHandlers(handlers =>
                {
                    Microsoft.Maui.Handlers.EntryHandler.Mapper.AppendToMapping("NoBorder", (handler, view) =>
                    {
#if ANDROID
                        handler.PlatformView.SetBackgroundColor(Android.Graphics.Color.Transparent);
#elif WINDOWS
                        handler.PlatformView.BorderThickness = new Microsoft.UI.Xaml.Thickness(0);
                        handler.PlatformView.Style = null;
#endif
                    });
                    Microsoft.Maui.Handlers.EditorHandler.Mapper.AppendToMapping("NoBorder", (handler, view) =>
                    {
#if ANDROID
                        handler.PlatformView.SetBackgroundColor(Android.Graphics.Color.Transparent);
#elif WINDOWS
                        handler.PlatformView.BorderThickness = new Microsoft.UI.Xaml.Thickness(0);
                        handler.PlatformView.Style = null;
#endif
                    });
                    Microsoft.Maui.Handlers.PickerHandler.Mapper.AppendToMapping("NoBorder", (handler, view) =>
                    {
#if ANDROID
                        handler.PlatformView.SetBackgroundColor(Android.Graphics.Color.Transparent);
#elif WINDOWS
                        handler.PlatformView.BorderThickness = new Microsoft.UI.Xaml.Thickness(0);
                        handler.PlatformView.Style = null;
#endif
                    });
                });

            // 注册图片生成服务（Singleton：API Key 配置在整个生命周期内保持）
            builder.Services.AddSingleton<IImageGenerationService, ImageGenerationService>();

            // 注册 Profile 管理服务（Singleton：Profile 数据在整个生命周期内保持）
            builder.Services.AddSingleton<IProfileService, ProfileService>();

            // 注册 Task 持久化存储服务（Singleton：管理本地 Task 数据和图片）
            builder.Services.AddSingleton<ITaskStorageService, TaskStorageService>();

            // 注册 Blob 存储服务（Singleton：内容寻址去重存储）
            builder.Services.AddSingleton<IBlobStorageService, BlobStorageService>();

            // 注册页面（Transient：每次导航创建新实例）
            builder.Services.AddTransient<MainPage>();
            builder.Services.AddTransient<TaskDetailPage>();
            builder.Services.AddTransient<ProfilePage>();
            builder.Services.AddTransient<ProfileEditPage>();
            builder.Services.AddTransient<ImageViewerPage>();

#if DEBUG
    		builder.Logging.AddDebug();
#endif

            var app = builder.Build();

            // 启动时异步加载 Profile 数据
            Task.Run(async () =>
            {
                var profileService = app.Services.GetRequiredService<IProfileService>();
                await profileService.LoadAsync();
            });

            return app;
        }
    }
}

