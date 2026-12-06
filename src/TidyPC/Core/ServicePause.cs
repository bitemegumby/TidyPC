using System;
using System.Collections.Generic;
using System.ServiceProcess;

namespace TidyPC.Core
{
    /// <summary>
    /// Stops Windows services for the length of a <c>using</c> block, then starts again the ones that were running.
    /// </summary>
    public sealed class ServicePause : IDisposable
    {
        private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);
        private readonly List<ServiceController> _toRestart = new List<ServiceController>();

        private ServicePause() { }

        public static ServicePause Pause(IEnumerable<string> serviceNames, List<string> notes)
        {
            var pause = new ServicePause();
            foreach (string name in serviceNames)
            {
                ServiceController sc = null;
                try
                {
                    sc = new ServiceController(name);
                    if (sc.Status == ServiceControllerStatus.Stopped)
                    {
                        sc.Dispose();
                        continue;
                    }
                    if (sc.Status != ServiceControllerStatus.StopPending) sc.Stop();
                    sc.WaitForStatus(ServiceControllerStatus.Stopped, Timeout);
                    pause._toRestart.Add(sc);
                }
                catch (Exception)
                {
                    // Not installed, not stoppable, or took too long. Some files may just be skipped.
                    notes.Add("Couldn't pause the " + name + " service; files it was using were skipped.");
                    if (sc != null)
                    {
                        // It may still be on its way down; make sure it comes back.
                        pause._toRestart.Add(sc);
                    }
                }
            }
            return pause;
        }

        public void Dispose()
        {
            foreach (ServiceController sc in _toRestart)
            {
                try
                {
                    sc.Refresh();
                    if (sc.Status == ServiceControllerStatus.StopPending)
                        sc.WaitForStatus(ServiceControllerStatus.Stopped, Timeout);
                    if (sc.Status == ServiceControllerStatus.Stopped)
                    {
                        sc.Start();
                        sc.WaitForStatus(ServiceControllerStatus.Running, Timeout);
                    }
                }
                catch (Exception)
                {
                    // Windows starts these services again on its own when it needs them.
                }
                finally
                {
                    sc.Dispose();
                }
            }
            _toRestart.Clear();
        }
    }
}
