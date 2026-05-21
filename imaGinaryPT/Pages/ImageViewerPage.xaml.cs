namespace imaGinaryPT.Pages
{
    [QueryProperty(nameof(ImagePath), "ImagePath")]
    public partial class ImageViewerPage : ContentPage
    {
        private double _currentScale = 1;
        private double _startScale = 1;
        private double _xOffset;
        private double _yOffset;

        private string? _imagePath;
        public string? ImagePath
        {
            get => _imagePath;
            set
            {
                _imagePath = value;
                if (!string.IsNullOrEmpty(value) && File.Exists(value))
                    ViewerImage.Source = ImageSource.FromFile(value);
            }
        }

        public ImageViewerPage()
        {
            InitializeComponent();
            SetupGestures();
        }

        private void SetupGestures()
        {
#if ANDROID
            SetupAndroidGestures();
#else
            var pinch = new PinchGestureRecognizer();
            pinch.PinchUpdated += OnPinchUpdated;
            ViewerImage.GestureRecognizers.Add(pinch);

            var pan = new PanGestureRecognizer();
            pan.PanUpdated += OnPanUpdated;
            ViewerImage.GestureRecognizers.Add(pan);

            var doubleTap = new TapGestureRecognizer { NumberOfTapsRequired = 2 };
            doubleTap.Tapped += OnDoubleTapped;
            ViewerImage.GestureRecognizers.Add(doubleTap);

            ViewerImage.HandlerChanged += OnImageHandlerChanged;
#endif
        }

#if ANDROID
        private void SetupAndroidGestures()
        {
            RootGrid.HandlerChanged += (_, _) =>
            {
                if (RootGrid.Handler?.PlatformView is Android.Views.View nativeView)
                {
                    var context = nativeView.Context!;
                    var scaleDetector = new Android.Views.ScaleGestureDetector(context, new ScaleListener(this));
                    var gestureDetector = new Android.Views.GestureDetector(context, new GestureListener(this));

                    nativeView.Touch += (s, e) =>
                    {
                        var ev = e.Event!;
                        scaleDetector.OnTouchEvent(ev);
                        gestureDetector.OnTouchEvent(ev);
                        e.Handled = true;
                    };
                }
            };
        }

        private class ScaleListener : Android.Views.ScaleGestureDetector.SimpleOnScaleGestureListener
        {
            private readonly ImageViewerPage _page;
            public ScaleListener(ImageViewerPage page) => _page = page;

            public override bool OnScale(Android.Views.ScaleGestureDetector detector)
            {
                _page._currentScale = Math.Clamp(_page._currentScale * detector.ScaleFactor, 0.5, 8);
                _page.ViewerImage.Scale = _page._currentScale;
                return true;
            }
        }

        private class GestureListener : Android.Views.GestureDetector.SimpleOnGestureListener
        {
            private readonly ImageViewerPage _page;
            public GestureListener(ImageViewerPage page) => _page = page;

            public override bool OnScroll(Android.Views.MotionEvent? e1, Android.Views.MotionEvent e2, float distanceX, float distanceY)
            {
                _page._xOffset -= distanceX / (float)Microsoft.Maui.Devices.DeviceDisplay.MainDisplayInfo.Density;
                _page._yOffset -= distanceY / (float)Microsoft.Maui.Devices.DeviceDisplay.MainDisplayInfo.Density;
                _page.ViewerImage.TranslationX = _page._xOffset;
                _page.ViewerImage.TranslationY = _page._yOffset;
                return true;
            }

            public override bool OnDoubleTap(Android.Views.MotionEvent e)
            {
                if (_page._currentScale > 1.1)
                {
                    _page._currentScale = 1;
                    _page.ViewerImage.Scale = 1;
                    _page.ViewerImage.TranslationX = 0;
                    _page.ViewerImage.TranslationY = 0;
                    _page._xOffset = 0;
                    _page._yOffset = 0;
                }
                else
                {
                    _page._currentScale = 3;
                    _page.ViewerImage.Scale = 3;
                }
                return true;
            }

            public override bool OnDown(Android.Views.MotionEvent e) => true;
        }
#endif

#if !ANDROID
        private void OnImageHandlerChanged(object? sender, EventArgs e)
        {
#if WINDOWS
            if (ViewerImage.Handler?.PlatformView is Microsoft.UI.Xaml.UIElement nativeView)
                nativeView.PointerWheelChanged += OnNativePointerWheelChanged;
#endif
        }

#if WINDOWS
        private void OnNativePointerWheelChanged(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs e)
        {
            var point = e.GetCurrentPoint(sender as Microsoft.UI.Xaml.UIElement);
            int delta = point.Properties.MouseWheelDelta;
            double factor = delta > 0 ? 1.15 : 1.0 / 1.15;
            _currentScale = Math.Clamp(_currentScale * factor, 0.5, 8);
            ViewerImage.Scale = _currentScale;
            e.Handled = true;
        }
#endif

        private void OnPinchUpdated(object? sender, PinchGestureUpdatedEventArgs e)
        {
            switch (e.Status)
            {
                case GestureStatus.Started:
                    _startScale = _currentScale;
                    break;
                case GestureStatus.Running:
                    _currentScale = Math.Clamp(_startScale * e.Scale, 0.5, 8);
                    ViewerImage.Scale = _currentScale;
                    break;
            }
        }

        private void OnPanUpdated(object? sender, PanUpdatedEventArgs e)
        {
            switch (e.StatusType)
            {
                case GestureStatus.Running:
                    ViewerImage.TranslationX = _xOffset + e.TotalX;
                    ViewerImage.TranslationY = _yOffset + e.TotalY;
                    break;
                case GestureStatus.Completed:
                    _xOffset = ViewerImage.TranslationX;
                    _yOffset = ViewerImage.TranslationY;
                    break;
            }
        }

        private void OnDoubleTapped(object? sender, TappedEventArgs e)
        {
            if (_currentScale > 1.1)
            {
                _currentScale = 1;
                ViewerImage.Scale = 1;
                ViewerImage.TranslationX = 0;
                ViewerImage.TranslationY = 0;
                _xOffset = 0;
                _yOffset = 0;
            }
            else
            {
                _currentScale = 3;
                ViewerImage.Scale = 3;
            }
        }
#endif

        private async void OnCloseClicked(object? sender, EventArgs e)
        {
            await Shell.Current.GoToAsync("..");
        }
    }
}