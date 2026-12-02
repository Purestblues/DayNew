using System.IO;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Threading;
using DayNew.Services;
using Xunit;

namespace DayNew.SyncTests;

public sealed class InteractionRegressionTests
{
    [Fact]
    public void TrayDoubleClickOpensWithoutTogglingAndSingleClickStillToggles()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            try
            {
                var opens = 0;
                var toggles = 0;
                using var tray = new TrayService(IntPtr.Zero, () => opens++, () => toggles++,
                    () => false, _ => { }, () => false, _ => { }, () => { });
                var timer = (DispatcherTimer)typeof(TrayService)
                    .GetField("_singleClickTimer", BindingFlags.NonPublic | BindingFlags.Instance)!
                    .GetValue(tray)!;
                timer.Interval = TimeSpan.FromMilliseconds(20);

                tray.HandleWindowMessage(TrayService.WmTrayCallback, (IntPtr)0x0202);
                tray.HandleWindowMessage(TrayService.WmTrayCallback, (IntPtr)0x0203);
                tray.HandleWindowMessage(TrayService.WmTrayCallback, (IntPtr)0x0202);
                Pump();
                Assert.Equal(1, opens);
                Assert.Equal(0, toggles);

                tray.HandleWindowMessage(TrayService.WmTrayCallback, (IntPtr)0x0202);
                Pump();
                Assert.Equal(1, opens);
                Assert.Equal(1, toggles);

                tray.HandleWindowMessage(TrayService.WmTrayCallback, (IntPtr)0x0202);
                tray.Dispose();
                Pump();
                Assert.Equal(1, toggles);
            }
            catch (Exception ex) { failure = ex; }
            finally { app.Shutdown(); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(10)));
        if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    [Theory]
    [InlineData("StartChimeWav", 0.35, 0.50)]
    [InlineData("CompleteChimeWav", 0.45, 0.62)]
    public void FocusChimesHaveAudibleHeadroomWithoutClipping(string field, double minPeak, double maxPeak)
    {
        var wav = ((Lazy<byte[]>)typeof(FocusSoundService)
            .GetField(field, BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!).Value;
        using var reader = new BinaryReader(new MemoryStream(wav));
        reader.BaseStream.Position = 40;
        Assert.Equal(wav.Length - 44, reader.ReadInt32());
        var peak = 0;
        while (reader.BaseStream.Position < reader.BaseStream.Length)
            peak = Math.Max(peak, Math.Abs((int)reader.ReadInt16()));
        Assert.InRange(peak / (double)short.MaxValue, minPeak, maxPeak);
    }

    private static void Pump()
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }
}
