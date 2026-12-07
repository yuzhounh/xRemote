using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Timers;
using System.Windows;
using _1RM.Model;
using _1RM.Model.Protocol;
using _1RM.Model.Protocol.Base;
using _1RM.Model.ProtocolRunner;
using _1RM.Model.ProtocolRunner.Default;
using _1RM.Utils;
using _1RM.View;
using _1RM.View.Host;
using _1RM.View.Host.ProtocolHosts;
using Shawn.Utils;
using Shawn.Utils.Wpf;
using Stylet;

namespace _1RM.Service
{
    public partial class SessionControlService
    {
        private static readonly HashSet<Process> _watching = new HashSet<Process>();
        public static void AddUnHostingWatch(Process? process, ProtocolBase protocol)
        {
            if(process == null) return;
            if (string.IsNullOrWhiteSpace(protocol.CommandAfterDisconnected)) return;
            try
            {
                // Add monitoring for process PID  monitoring; callback when the process closes
                process.Exited += (sender, args) => { protocol.RunScriptAfterDisconnected(); };
                process.EnableRaisingEvents = true;
                _watching.Add(process);
            }
            catch (Exception e)
            {
                SimpleLogHelper.Warning(e);
            }

            var ps = Process.GetProcesses();
            foreach (var p in _watching.ToArray())
            {
                try
                {
                    // Find process.Pid exists
                    if (ps.Any(x => x.Id == p.Id)) continue;
                    _watching.Remove(p);
                }
                catch (Exception)
                {
                    // ignored
                }
            }
        }
    }
}