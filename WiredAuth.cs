using System;
using System.IO;
using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Text;
using System.Text.RegularExpressions;

internal static class WiredAuth {
    const string Model="Realtek PCIe GbE Family Controller";
    static string Netsh {get{return Path.Combine(Environment.SystemDirectory,"netsh.exe");}}
    static string Folder {get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Mentorust");}}
    internal static bool Enabled {get{return !File.Exists(Path.Combine(Folder,"manual-mode"));}}
    internal static void SetAuto(bool on){
        Directory.CreateDirectory(Folder);
        var file=Path.Combine(Folder,"manual-mode");
        if(on)File.Delete(file);else File.WriteAllText(file,"1");
    }
    static NetworkInterface Target(){
        NetworkInterface target=null;
        foreach(var nic in NetworkInterface.GetAllNetworkInterfaces()){
            if(!nic.Description.Contains(Model))continue;
            if(target!=null || nic.NetworkInterfaceType!=NetworkInterfaceType.Ethernet)return null;
            if(!Regex.IsMatch(nic.Name,@"\A[\p{L}\p{Nd} _().-]{1,128}\z"))return null;
            target=nic;
        }
        return target;
    }
    static string Query(string args){
        var psi=new ProcessStartInfo(Netsh,"lan show "+args){
            UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,
            WorkingDirectory=Environment.SystemDirectory
        };
        using(var p=Process.Start(psi))
        using(var data=new MemoryStream()){
            var copy=p.StandardOutput.BaseStream.CopyToAsync(data);
            if(!p.WaitForExit(6000)){try{p.Kill();}catch{}return "";}
            if(!copy.Wait(2000)||p.ExitCode!=0)return "";
            var bytes=data.ToArray();
            if(bytes.Length>2 && (bytes[1]==0 || (bytes[0]==255&&bytes[1]==254)))return Encoding.Unicode.GetString(bytes);
            try{return new UTF8Encoding(false,true).GetString(bytes);}
            catch(DecoderFallbackException){return Encoding.GetEncoding(System.Globalization.CultureInfo.CurrentCulture.TextInfo.OEMCodePage).GetString(bytes);}
        }
    }
    // 1 = enabled, 0 = disabled, -1 = unrecognized or ambiguous.
    static int State(string text,string name){
        int result=-1;
        foreach(string raw in text.Split('\n')){
            var line=raw.Trim();
            if(!line.Contains("\""+name+"\"")&&!line.Contains("“"+name+"”"))continue;
            if(result!=-1)return -1;
            if(line.IndexOf("Auto connection logic is disabled on interface",StringComparison.OrdinalIgnoreCase)>=0 ||
               Regex.IsMatch(line,"禁用.*自动连接|自动连接.*禁用|关闭.*自动连接"))result=0;
            else if(line.IndexOf("Auto connection logic is enabled on interface",StringComparison.OrdinalIgnoreCase)>=0 ||
               Regex.IsMatch(line,"启用.*自动连接|自动连接.*启用"))result=1;
        }
        return result;
    }
    static bool Eligible(string text){
        if(Regex.IsMatch(text,@"(?i)group policy|组策略|计算机策略|machine policy"))return false;
        return Regex.IsMatch(text,@"(?im)^\s*(Applied|已应用|应用)\s*[:：]\s*(User Profile|用户配置文件)\s*$")
            && Regex.IsMatch(text,@"(?im)^\s*802\.1x\s*[:：]\s*(Enabled|已启用|启用)\s*$")
            && Regex.IsMatch(text,@"(?im)^\s*802\.1x\s*[:：]\s*(Not Enforced|不强制|未强制|未强制执行|不强制执行)\s*$");
    }
    static string Apply(NetworkInterface n,bool enable){
        var now=Target();
        if(now==null || now.Id!=n.Id || now.Name!=n.Name)return "网卡发生变化，未修改";
        var psi=new ProcessStartInfo(Netsh,"lan set autoconfig enabled="+(enable?"yes":"no")+" interface=\""+n.Name+"\""){
            UseShellExecute=true,Verb="runas",WorkingDirectory=Environment.SystemDirectory,WindowStyle=ProcessWindowStyle.Hidden
        };
        using(var p=Process.Start(psi)){
            if(!p.WaitForExit(15000)||p.ExitCode!=0)return "Windows 有线认证设置未完成";
        }
        if(State(Query("settings"),n.Name)!=(enable?1:0))return "无法确认设置结果，请检查 Windows 有线认证";
        return enable?"已恢复 Windows 有线自动认证":"已关闭目标网卡的 Windows 自动认证";
    }
    internal static string Check(bool repair){
        try{
            if(repair&&!Enabled)return "已按用户设置跳过自动修复";
            var n=Target();if(n==null)return "未找到唯一匹配的有线网卡，跳过";
            int state=State(Query("settings"),n.Name);
            if(state==0)return "目标网卡的 Windows 自动认证已关闭";
            if(state!=1)return "未识别 Windows 有线配置，跳过";
            if(!Eligible(Query("profiles interface=\""+n.Name+"\"")))return "无可自动修改的用户认证配置，跳过";
            if(!repair)return "检测到 Windows 有线认证冲突";
            return Apply(n,false);
        }catch(System.ComponentModel.Win32Exception ex){return ex.NativeErrorCode==1223?"用户取消管理员授权，保留原设置":"Windows 有线认证检查失败";}
        catch{return "无法检查 Windows 有线认证，保留原设置";}
    }
    internal static string Restore(){
        try{
            var n=Target();if(n==null)return "未找到唯一匹配的有线网卡";
            int state=State(Query("settings"),n.Name);
            if(state<0)return "无法确认网卡状态，未修改";
            SetAuto(false);
            return state==1?"Windows 自动认证已开启":Apply(n,true);
        }catch{return "未完成恢复，请检查管理员授权及网卡设置";}
    }
    internal static bool Test(){
        string sample="Auto connection logic is enabled on interface \"以太网 2\"\nAuto connection logic is disabled on interface \"以太网\"";
        string user="Applied: User Profile\n802.1x : Enabled\n802.1x : Not Enforced\n";
        return State(sample,"以太网")==0 && State(sample,"以太网 2")==1 && State(sample,"以太")==-1 &&
            State("已在接口“以太网”上启用自动连接逻辑","以太网")==1 &&
            State("unknown","以太网")==-1 && State(sample+"\n"+sample,"以太网")==-1 &&
            Eligible(user) && !Eligible(user.Replace("Not Enforced","Enforced")) &&
            !Eligible(user.Replace("Enabled","Disabled")) && !Eligible(user+"Group Policy") &&
            Eligible("已应用: 用户配置文件\n802.1X: 已启用\n802.1X: 未强制执行") && !Eligible("");
    }
}
