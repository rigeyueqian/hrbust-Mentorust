using System;
using System.Diagnostics;
using System.IO;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

// Keep one invisible top-level window for the lifetime of this authenticated client.
sealed class Session : Form {
    const int QueryEnd = 0x11, End = 0x16;
    [DllImport("kernel32.dll")] static extern bool SetProcessShutdownParameters(uint level, uint flags);
    [DllImport("wpcap.dll", CallingConvention=CallingConvention.Cdecl)]
    static extern IntPtr pcap_open_live(string device,int snap,int promisc,int timeout,StringBuilder error);
    [DllImport("wpcap.dll", CallingConvention=CallingConvention.Cdecl)]
    static extern int pcap_sendpacket(IntPtr handle,byte[] packet,int length);
    [DllImport("wpcap.dll", CallingConvention=CallingConvention.Cdecl)]
    static extern void pcap_close(IntPtr handle);
    readonly Action send;
    bool sent;
    Session(Action action) { send=action; ShowInTaskbar=false; }
    protected override void WndProc(ref Message m) {
        if(m.Msg==QueryEnd){m.Result=new IntPtr(1);return;}
        if(m.Msg==End){
            if(m.WParam!=IntPtr.Zero && !sent){
                sent=true;
                try { send(); } catch { Log("下线发送异常"); }
            }
            m.Result=IntPtr.Zero;return;
        }
        base.WndProc(ref m);
    }
    static void Log(string text){
        try{
            string dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Mentorust");
            Directory.CreateDirectory(dir);
            File.AppendAllText(Path.Combine(dir,"session.log"),DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")+" "+text+Environment.NewLine,Encoding.UTF8);
        }catch{}
    }
    static byte[] Frame(byte[] mac,string dest){
        if(mac.Length!=6 || dest.Length!=12)throw new ArgumentException();
        byte[] packet=new byte[60];
        for(int i=0;i<6;i++)packet[i]=Convert.ToByte(dest.Substring(i*2,2),16);
        Buffer.BlockCopy(mac,0,packet,6,6);
        // IEEE 802.1X EAPOL-Logoff, version 1, payload length 0, Ethernet padding.
        packet[12]=0x88;packet[13]=0x8e;packet[14]=1;packet[15]=2;
        return packet;
    }
    static int Test(){
        int count=0;
        using(var f=new Session(delegate{count++;})){
            var query=Message.Create(f.Handle,QueryEnd,IntPtr.Zero,IntPtr.Zero);
            f.WndProc(ref query);
            var cancel=Message.Create(f.Handle,End,IntPtr.Zero,IntPtr.Zero);
            f.WndProc(ref cancel);
            if(query.Result.ToInt32()!=1||count!=0)return 10;
            var end=Message.Create(f.Handle,End,new IntPtr(1),IntPtr.Zero);
            f.WndProc(ref end);f.WndProc(ref end);
            var frame=Frame(new byte[]{2,3,4,5,6,7},"0180c2000003");
            return count==1 && frame.Length==60 && BitConverter.ToString(frame,0,18)=="01-80-C2-00-00-03-02-03-04-05-06-07-88-8E-01-02-00-00"?0:11;
        }
    }
    [STAThread] static int Main(string[] args){
        IntPtr dev=IntPtr.Zero;
        try {
            if(args.Length==1 && args[0]=="test")return Test();
            if(args.Length!=2)return 1;
            using(var parent=Process.GetProcessById(int.Parse(args[0]))){
                var expected=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Mentorust.exe");
                if(!String.Equals(parent.MainModule.FileName,expected,StringComparison.OrdinalIgnoreCase)
                    ||parent.SessionId!=Process.GetCurrentProcess().SessionId)return 2;
                foreach(var nic in NetworkInterface.GetAllNetworkInterfaces()){
                    if(!nic.Description.Contains("Realtek PCIe GbE Family Controller")||nic.OperationalStatus!=OperationalStatus.Up)continue;
                    byte[] packet=Frame(nic.GetPhysicalAddress().GetAddressBytes(),args[1]);
                    dev=pcap_open_live(@"\Device\NPF_"+nic.Id,1,0,200,new StringBuilder(256));
                    if(dev==IntPtr.Zero){Log("网卡打开失败");return 3;}
                    SetProcessShutdownParameters(0x300,0);
                    using(var window=new Session(delegate{
                        Log(pcap_sendpacket(dev,packet,packet.Length)==0?"已向网卡提交下线请求":"下线请求提交失败");
                    }))
                    using(var timer=new Timer()){
                        var handle=window.Handle;
                        timer.Interval=2000;
                        timer.Tick+=delegate{if(parent.HasExited)Application.ExitThread();};
                        timer.Start();Log("已监听系统结束会话通知");
                        Application.Run();
                    }
                    return 0;
                }
                Log("未识别有线网卡");return 4;
            }
        }catch(Exception e){Log(e.GetType().Name);return 5;}
        finally{if(dev!=IntPtr.Zero)pcap_close(dev);}
    }
}
