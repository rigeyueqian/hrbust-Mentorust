using System;
using System.Diagnostics;
using System.IO;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Threading;

class Silent {
    [DllImport("advapi32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern bool CredReadW(string key,uint type,uint flags,out IntPtr result);
    [DllImport("advapi32.dll")] static extern void CredFree(IntPtr p);
    static bool Saved(){
        IntPtr p;
        if(!CredReadW("Mentorust/HRBUST/Wired",1,0,out p))return false;
        CredFree(p);return true;
    }
    static bool Ready(){
        foreach(var n in NetworkInterface.GetAllNetworkInterfaces())
            if(n.Description.Contains("Realtek PCIe GbE Family Controller") && n.OperationalStatus==OperationalStatus.Up)return true;
        return false;
    }
    static bool Running(string name){
        foreach(var p in Process.GetProcessesByName(name)){
            using(p){if(p.SessionId==Process.GetCurrentProcess().SessionId)return true;}
        }
        return false;
    }
    static readonly object sync=new object();
    static void Log(string text){
        lock(sync){
            try{
                var path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Mentorust");
                Directory.CreateDirectory(path);
                var file=Path.Combine(path,"startup.log");
                if(File.Exists(file)&&new FileInfo(file).Length>131072)File.WriteAllText(file,"");
                File.AppendAllText(file,DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")+" "+text+Environment.NewLine,System.Text.Encoding.UTF8);
            }catch{}
        }
    }
    static int Main(string[] args){
        try{
            bool check=args.Length==1 && args[0]=="check";
            if(args.Length!=0 && !check)return 10;
            bool first;
            using(var guard=new Mutex(true,@"Local\MentorustWiredLogon",out first)){
                if(!first)return 11;
                var dir=AppDomain.CurrentDomain.BaseDirectory;
                Log(check?"检查网卡":"等待有线网络");
                int[] delays={0,15,30,60,120};
                foreach(int delay in delays){
                    Thread.Sleep(delay*1000);
                    if(!check){
                        while(!Ready())Thread.Sleep(5000);
                        if(Running("8021x")||Running("RuijieSupplicant")||Running("Mentorust")){Log("已有客户端运行");return 0;}
                    }
                    if(!Saved()){Log("未找到凭据");return 12;}
                    var info=new ProcessStartInfo(Path.Combine(dir,"Mentorust.exe"),check?"check":"connect"){
                        WorkingDirectory=dir,UseShellExecute=false,CreateNoWindow=true,
                        RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,
                        StandardErrorEncoding=System.Text.Encoding.UTF8
                    };
                    info.EnvironmentVariables["MENTORUST_MAX_RETRIES"]="1";
                    using(var client=new Process()){
                        client.StartInfo=info;
                        bool accepted=false;
                        client.ErrorDataReceived+=delegate(object o,DataReceivedEventArgs e){
                            string line=e.Data;if(line==null)return;
                            if(line.Contains("认证成功...")){accepted=true;Log("收到认证成功");return;}
                            foreach(var s in new[]{"寻找认证服务器","发送用户名","发送密码","认证失败","掉线","系统提示","认证服务器无响应","监听网卡数据包失败","未找到网卡","账号密码错误","网卡没有连接","已在线","重复登录","用户不存在","不允许","等待","网络异常","panic","error:"})
                                if(line.Contains(s))Log(s);
                        };
                        Log("启动客户端");
                        client.Start();client.StandardInput.Close();client.BeginErrorReadLine();client.BeginOutputReadLine();
                        client.WaitForExit();
                        int code=client.ExitCode;Log("退出码 "+code);
                        if(check)return code;
                        if(code==1||code==2||code==3)return code;
                        if(code!=4&&code!=-1&&code!=-2&&code!=0)return code;
                        if(delay==120)return code==0?15:code;
                        Log(accepted?"连接中断，稍后重试":"尚未连接，稍后重试");
                    }
                }
                return 15;
            }
        }catch(Exception e){Log(e.GetType().Name);return 14;}
    }
}
