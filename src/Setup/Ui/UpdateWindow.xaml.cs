using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Creaps.Setup.Ui
{
    public partial class UpdateWindow : Window
    {
        readonly UpdateModel model;
        TimeSpan last;

        public UpdateWindow(UpdateModel model)
        {
            InitializeComponent();
            this.model = model;
            DataContext = model;
            Card.Clip = new RectangleGeometry(new Rect(0, 0, Card.Width, Card.Height), 16, 16);
            TitleBar.MouseLeftButtonDown += (s, e) => { if (e.ButtonState == MouseButtonState.Pressed) DragMove(); };
            if (model.AppIcon != null) Icon = model.AppIcon;
            model.RequestClose += Close;
            CompositionTarget.Rendering += OnFrame;
        }

        void OnFrame(object sender, EventArgs e)
        {
            var t = ((RenderingEventArgs)e).RenderingTime;
            double dt = last == TimeSpan.Zero ? 0.016 : Math.Min(0.1, (t - last).TotalSeconds);
            last = t;
            model.Tick(dt);
        }

        void Minimize_Click(object s, RoutedEventArgs e) => WindowState = WindowState.Minimized;

        protected override void OnClosing(CancelEventArgs e)
        {
            // While working, closing means cancel (only possible before the install itself starts).
            if (model.IsBusy) { e.Cancel = true; if (model.CanCancel) model.CancelCommand.Execute(null); return; }
            CompositionTarget.Rendering -= OnFrame;
            base.OnClosing(e);
        }
    }
}
