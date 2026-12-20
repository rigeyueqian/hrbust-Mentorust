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
    static int Delay(int code,bool accepted,bool blocked,int failures){
        if(blocked || code==0 || code==12)return -1;
        if(!accepted && (code==1 || code==2 || code==3))return -1;
        if(accepted)return 4;
        int[] backoff={8,20,45,90,180,300};
        return backoff[Math.Min(failures,backoff.Length-1)];
    }
    static bool Blocked(string line){
        if(!line.Contains("系统提示"))return false;
        foreach(string s in new[]{"密码错误","密码不正确","密码有误","用户名错误","锁定","欠费","账号停用","帐号停用","禁用","禁止登录","用户不存在","不允许","超出限制","次数过多","口令错误","口令不正确","已被绑定"})
            if(line.Contains(s))return true;
        return false;
    }
    static int Main(string[] args){
        try{
            if(args.Length==1 && args[0]=="test"){
                return Delay(3,true,false,0)==4 && Delay(3,false,false,1)<0 &&
                    Delay(3,true,true,0)<0 && Delay(4,false,false,100)==300 &&
                    Delay(-1,false,false,0)==8 && Delay(0,true,false,0)<0 &&
                    Blocked("系统提示：密码错误") && !Blocked("报错预测：账号密码错误") ? 0 : 20;
            }
            bool check=args.Length==1 && args[0]=="check";
            if(args.Length!=0 && !check)return 10;
            bool first;
            using(var guard=new Mutex(true,@"Local\MentorustWiredLogon",out first)){
                if(!first)return 11;
                var dir=AppDomain.CurrentDomain.BaseDirectory;
                int failures=0,brief=0;
                Log(check?"检查网卡":"等待有线网络");
                for(;;){
                    if(!check){
                        while(!Ready())Thread.Sleep(3000);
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
                        bool accepted=false,blocked=false;
                        var online=new Stopwatch();
                        client.ErrorDataReceived+=delegate(object o,DataReceivedEventArgs e){
                            string line=e.Data;if(line==null)return;
                            if(line.Contains("认证成功...")){
                                if(!accepted)online.Start();
                                accepted=true;Log("收到认证成功");return;
                            }
                            if(Blocked(line)){blocked=true;Log("服务器返回拒绝");}
                            if(line.Contains("系统提示")){
                                string reason="服务器返回拒绝，原因未分类";
                                foreach(string s in new[]{"密码错误","密码不正确","密码有误","用户名错误","锁定","欠费","账号停用","帐号停用","禁用","禁止登录","用户不存在","超出限制","次数过多","口令错误","口令不正确","已被绑定","认证方式","认证模式","接入方式","重新认证","共享","代理","客户端版本","不允许","心跳","超时","重认证","重复登录","已在线","IP地址","网卡","绑定","流量","会话","离线","下线","网络异常","强制","连接数"})
                                    if(line.Contains(s)){reason="服务器提示涉及"+s;Log(reason);}
                                if(reason.Contains("未分类"))Log(reason);return;
                            }
                            if(line.Contains("报错预测"))return;
                            foreach(var s in new[]{"寻找认证服务器","发送用户名","发送密码","掉线","认证服务器无响应","监听网卡数据包失败","未找到网卡","未能启动关机下线助手","panic"})
                                if(line.Contains(s)){Log(s);break;}
                        };
                        Log("启动客户端");
                        client.Start();client.StandardInput.Close();client.BeginErrorReadLine();client.BeginOutputReadLine();
                        client.WaitForExit();
                        int code=client.ExitCode;Log("退出码 "+code);
                        if(check)return code;
                        if(accepted){failures=0;brief=online.Elapsed.TotalSeconds<60?brief+1:0;}
                        int delay=Delay(code,accepted,blocked,failures);
                        if(delay<0){Log(code==0?"已停止":"认证被拒或启动失败，暂停自动尝试");return code;}
                        if(brief>=3)delay=Math.Max(delay,180);
                        if(!accepted)failures=Math.Min(failures+1,6);
                        Log((accepted?"已认证会话中断":"连接暂不可用")+"，"+delay+" 秒后重连");
                        Thread.Sleep(delay*1000);
                    }
                }
            }
        }catch(Exception e){Log(e.GetType().Name);return 14;}
    }
}
