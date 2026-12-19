using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace Creaps.Setup.Ui
{
    public partial class MainWindow : Window
    {
        readonly SetupModel model;
        public IShell Shell { get; }
        TimeSpan lastFrame;

        public MainWindow(SetupModel model)
        {
            InitializeComponent();
            this.model = model;
            DataContext = model;
            var shell = new Shell();
            Shell = (IShell)shell;
            Host.Content = shell;
            const double radius = 16;
            Shadow.CornerRadius = Edge.CornerRadius = new CornerRadius(radius);
            // Round the card's corners.
            shell.Clip = new RectangleGeometry(new Rect(0, 0, shell.Width, shell.Height), radius, radius);
            Shell.DragArea.MouseLeftButtonDown += (s, e) => { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };
            if (model.Pkg.Icon != null)
                try { Icon = BitmapFrame.Create(new System.IO.MemoryStream(model.Pkg.Icon)); } catch { }
            model.RequestClose += Close;
            CompositionTarget.Rendering += OnFrame;
            Loaded += (s, e) => Appear();
        }

        void OnFrame(object sender, EventArgs e)
        {
            var t = ((RenderingEventArgs)e).RenderingTime;
            double dt = lastFrame == TimeSpan.Zero ? 0.016 : Math.Min(0.1, (t - lastFrame).TotalSeconds);
            lastFrame = t;
            model.Tick(dt);
        }

        void Appear()
        {
            if (Anim.Disabled) { Root.Opacity = 1; RootShift.Y = 0; return; }
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            Root.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)) { EasingFunction = ease });
            RootShift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(8, 0, TimeSpan.FromMilliseconds(320)) { EasingFunction = ease });
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            // Closing mid-install would leave things half done; the engine has its own rollback, but don't invite it.
            if (model.IsBusy) { e.Cancel = true; return; }
            CompositionTarget.Rendering -= OnFrame;
            base.OnClosing(e);
        }
    }
}
