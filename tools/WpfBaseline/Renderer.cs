using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace SeedBomb.WpfBaseline;

internal static class Renderer
{
    public static void Drain() =>
        Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

    public static void Settle()
    {
        Drain();
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer(DispatcherPriority.ApplicationIdle)
        {
            Interval = TimeSpan.FromMilliseconds(400),
        };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            frame.Continue = false;
        };
        timer.Start();
        Dispatcher.PushFrame(frame);
        Drain();
    }

    public static void Show(Window window, int width, int height)
    {
        // Run the app's source initialization before positioning the capture surface.
        window.IsHitTestVisible = false;
        window.WindowStartupLocation = WindowStartupLocation.Manual;
        new WindowInteropHelper(window).EnsureHandle();
        window.Left = SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth + width;
        window.Top = SystemParameters.VirtualScreenTop;
        window.Show();
        window.Width = width;
        window.Height = height;
        Drain();
        if (window.PointToScreen(new Point()).X <
            SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth)
            throw new InvalidOperationException("The capture window is not outside the virtual desktop.");
    }

    public static BitmapSource Render(Window window, int width, int height, Action beforeRender)
    {
        Settle();
        Keyboard.ClearFocus();
        Drain();

        var root = (FrameworkElement)window.Content;
        if (root.IsHitTestVisible || root.IsMouseOver)
            throw new InvalidOperationException("The capture content is receiving mouse input.");
        beforeRender();
        root.UpdateLayout();
        if (root.ActualWidth != width || root.ActualHeight != height)
            throw new InvalidOperationException(
                $"Root was {root.ActualWidth}x{root.ActualHeight}; expected {width}x{height}.");

        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(root);
        var pixels = new int[width * height];
        bitmap.CopyPixels(pixels, width * sizeof(int), 0);
        if (Array.TrueForAll(pixels, pixel => pixel == pixels[0]))
            throw new InvalidOperationException("The capture contains only one color.");
        return bitmap;
    }

    public static void Write(BitmapSource bitmap, string path)
    {
        var directory = Path.GetDirectoryName(path)
            ?? throw new ArgumentException("Capture path requires a directory.", nameof(path));
        Directory.CreateDirectory(directory);
        using var stream = File.Create(path);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        encoder.Save(stream);
    }

    public static void Complete(Task task)
    {
        PumpUntilComplete(task);
        task.GetAwaiter().GetResult();
    }

    public static T Complete<T>(Task<T> task)
    {
        PumpUntilComplete(task);
        return task.GetAwaiter().GetResult();
    }

    private static void PumpUntilComplete(Task task)
    {
        if (!task.IsCompleted)
        {
            var frame = new DispatcherFrame();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
            timer.Tick += (_, _) => frame.Continue = false;
            task.GetAwaiter().OnCompleted(() => frame.Continue = false);
            timer.Start();
            Dispatcher.PushFrame(frame);
            timer.Stop();
        }
        if (!task.IsCompleted)
            throw new TimeoutException("A baseline operation did not complete on the dispatcher.");
    }
}
