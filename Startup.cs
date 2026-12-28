using System;
using System.IO;
using System.Security.Principal;
using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace CampusTun {
    internal sealed class Options {
        internal bool Linked, Active, Started, Early=true, Repeat;
        internal Guid? Pinned;
        static string Key { get { return @"SOFTWARE\WiFiTunHelper\"+LoginTask.Sid; } }
        internal string Encode() {
            int flags=(Linked?1:0)|(Active?2:0)|(Started?4:0)|(Early?8:0)|(Repeat?16:0);
            return flags.ToString(System.Globalization.CultureInfo.InvariantCulture)+"|"+(Pinned.HasValue?Pinned.Value.ToString("D"):"auto");
        }
        internal static Options Decode(string raw) {
            var parts=(raw??"").Split('|');
            int flags;
            Guid id=Guid.Empty;
            if(parts.Length!=2 || !Int32.TryParse(parts[0],out flags) || flags<0 || flags>31 ||
                (parts[1]!="auto" && (!Guid.TryParseExact(parts[1],"D",out id) || id==Guid.Empty))) return new Options();
            return new Options { Linked=(flags&1)!=0,Active=(flags&2)!=0,Started=(flags&4)!=0,
                Early=(flags&8)!=0, Repeat=(flags&16)!=0, Pinned=id==Guid.Empty ? (Guid?)null : id };
        }
        internal static Options Load() {
            using(var key=Registry.LocalMachine.OpenSubKey(Key))
                return Decode(key==null ? null : key.GetValue("Preferences") as string);
        }
        internal void Save() {
            using(var key=Registry.LocalMachine.CreateSubKey(Key))
                key.SetValue("Preferences",Encode(),RegistryValueKind.String);
        }
    }

    internal static class LoginTask {
        internal static readonly string Sid=WindowsIdentity.GetCurrent().User.Value;
        internal static readonly string Name="WiFiTunHelper-"+Sid;
        const string Owner="WiFiTunHelper.Login.3";
        static readonly string Folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"WiFiTunHelper-"+Sid);
        internal static readonly string Exe=Path.Combine(Folder,"WiFiTunHelper-3.0.exe");

        internal static dynamic Connect() {
            dynamic scheduler=Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service",true));
            scheduler.Connect();
            return scheduler;
        }
        internal static dynamic Definition(dynamic scheduler) {
            dynamic d=scheduler.NewTask(0);
            d.RegistrationInfo.Source=Owner;
            d.RegistrationInfo.Description="Wi-Fi TUN 助手 · 当前用户登录后启动到托盘";
            d.Principal.UserId=Sid;
            d.Principal.LogonType=3; // InteractiveToken
            d.Principal.RunLevel=1;  // HighestAvailable
            d.Settings.ExecutionTimeLimit="PT0S";
            d.Settings.MultipleInstances=2;
            d.Settings.DisallowStartIfOnBatteries=false;
            d.Settings.StopIfGoingOnBatteries=false;
            d.Settings.Enabled=true;
            dynamic trigger=d.Triggers.Create(9); // Logon
            trigger.UserId=Sid;
            trigger.Enabled=true;
            dynamic action=d.Actions.Create(0); // Exec
            action.Path=Exe;
            action.Arguments="--tray";
            action.WorkingDirectory=Folder;
            return d;
        }
        static dynamic Find(dynamic root) {
            dynamic existing;
            try { existing=root.GetTask(Name); }
            catch(COMException e) {
                if(e.ErrorCode==unchecked((int)0x80070002) || e.ErrorCode==unchecked((int)0x80070003)) return null;
                throw;
            }
            catch(FileNotFoundException) { return null; }
            catch(DirectoryNotFoundException) { return null; }
            if((string)existing.Definition.RegistrationInfo.Source!=Owner)
                throw new InvalidOperationException("同名任务不属于此助手，未修改。");
            return existing;
        }
        internal static bool IsEnabled() {
            dynamic scheduler=Connect();
            dynamic task=Find(scheduler.GetFolder(@"\"));
            if(task==null || !(bool)task.Enabled || !File.Exists(Exe)) return false;
            dynamic a=task.Definition.Actions[1];
            return String.Equals((string)a.Path,Exe,StringComparison.OrdinalIgnoreCase) && (string)a.Arguments=="--tray";
        }
        static void CheckPath(string path) {
            if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)
                throw new IOException("自启路径指向其他位置，请检查 Program Files。");
        }
        static bool Identical(string path,string other) {
            using(var a=File.OpenRead(path))
            using(var b=File.OpenRead(other)) {
                if(a.Length!=b.Length) return false;
                int x;
                while((x=a.ReadByte())>=0) if(x!=b.ReadByte()) return false;
                return true;
            }
        }
        internal static void Set(bool enable) {
            dynamic scheduler=Connect();
            dynamic root=scheduler.GetFolder(@"\");
            dynamic old=Find(root);
            string source=Assembly.GetExecutingAssembly().Location;
            if(!enable) {
                if(old!=null) root.DeleteTask(Name,0);
                // Never delete the running copy or any unrelated files.
                if(!String.Equals(source,Exe,StringComparison.OrdinalIgnoreCase) && File.Exists(Exe)) {
                    try {
                        CheckPath(Folder); CheckPath(Exe);
                        if(Identical(source,Exe)) File.Delete(Exe);
                    } catch(IOException) { } catch(UnauthorizedAccessException) { }
                }
                return;
            }
            // A scheduled elevated process must not run from a user-writable download folder.
            Directory.CreateDirectory(Folder);
            CheckPath(Folder);
            bool copied=false;
            if(!File.Exists(Exe)) { File.Copy(source,Exe,false); copied=true; }
            try {
                CheckPath(Exe);
                if(!Identical(source,Exe)) throw new IOException("已有不同的自启副本，未覆盖。");
                dynamic d=Definition(scheduler);
                root.RegisterTaskDefinition(Name,d,old==null ? 2 : 4,Sid,null,3,null);
            } catch {
                if(copied) try { File.Delete(Exe); } catch { }
                throw;
            }
        }
    }
}

