using System;
using System.Threading;
using System.Windows;

namespace DramaAdPopup
{
    public class App : Application
    {
        private const string MutexName = "DramaAdPopup_SingleInstance_Mutex_v1";
        private const string ShowEventName = "DramaAdPopup_ShowWindow_Event_v1";

        [STAThread]
        public static void Main(string[] args)
        {
            bool createdNew;
            using (var mutex = new Mutex(true, MutexName, out createdNew))
            {
                if (!createdNew)
                {
                    try
                    {
                        using (var existingEvent = EventWaitHandle.OpenExisting(ShowEventName))
                        {
                            existingEvent.Set();
                        }
                    }
                    catch
                    {
                        // Ignore if previous instance is shutting down.
                    }
                    return;
                }

                using (var showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName))
                {
                    var app = new App
                    {
                        ShutdownMode = ShutdownMode.OnExplicitShutdown
                    };

                    var window = new PopupWindow();
                    app.MainWindow = window;

                    var listenerThread = new Thread(() =>
                    {
                        while (!app.Dispatcher.HasShutdownStarted)
                        {
                            if (showEvent.WaitOne())
                            {
                                if (app.Dispatcher.HasShutdownStarted) break;
                                app.Dispatcher.BeginInvoke(new Action(() => window.ShowFromTray()));
                            }
                        }
                    })
                    {
                        IsBackground = true
                    };
                    listenerThread.Start();

                    app.SessionEnding += (s, e) => window.ExitApplication();
                    app.Exit += (s, e) =>
                    {
                        try { showEvent.Set(); } catch { }
                    };

                    window.Show();
                    app.Run();
                }

                GC.KeepAlive(mutex);
            }
        }
    }
}
