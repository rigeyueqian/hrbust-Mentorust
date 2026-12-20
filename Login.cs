using System;
using System.Windows.Forms;
using System.Drawing;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.ComponentModel;
using System.Text;
using System.IO;

class Login : Form {
    const string Key="Mentorust/HRBUST/Wired";
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct Credential {
        public uint flags,type;
        public string target,comment;
        public System.Runtime.InteropServices.ComTypes.FILETIME time;
        public uint size;
        public IntPtr data;
        public uint persist,count;
        public IntPtr attributes,alias;
        public string user;
    }
    [DllImport("advapi32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern bool CredWriteW(ref Credential c,uint flags);
    [DllImport("advapi32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern bool CredReadW(string k,uint type,uint flags,out IntPtr ptr);
    [DllImport("advapi32.dll")] static extern void CredFree(IntPtr ptr);
    [DllImport("advapi32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern bool CredDeleteW(string k,uint type,uint flags);
    static bool Exists(string k){
        IntPtr ptr;
        if(CredReadW(k,1,0,out ptr)){CredFree(ptr);return true;}
        int e=Marshal.GetLastWin32Error();
        if(e==1168)return false;
        throw new Win32Exception(e);
    }
    static void Save(string k,string u,string p){
        if(u.Length==0||p.Length==0||Encoding.UTF8.GetByteCount(u)>128||Encoding.UTF8.GetByteCount(p)>256)
            throw new Exception("请填写账号和密码，并检查长度。");
        Credential c=new Credential();
        c.target=k;c.user=u;c.type=1;c.persist=2;c.size=(uint)p.Length*2;
        c.data=Marshal.StringToCoTaskMemUni(p);
        try{if(!CredWriteW(ref c,0))throw new Win32Exception();}
        finally{Marshal.ZeroFreeCoTaskMemUnicode(c.data);}
    }
    TextBox user=new TextBox(),pass=new TextBox();
    Label status=new Label();
    Button connect=new Button(),save=new Button(),remove=new Button();
    T Add<T>(T item,string text,int x,int y,int w,int h) where T:Control{
        item.Text=text;item.SetBounds(x,y,w,h);Controls.Add(item);return item;
    }
    void Report(string text,bool error){
        status.ForeColor=error?Color.Firebrick:Color.Teal;status.Text=text;
    }
    Login(){
        Text="Mentorust · 有线校园网"; Font=new Font("Microsoft YaHei UI",10);
        AutoScaleMode=AutoScaleMode.Dpi;AutoScaleDimensions=new SizeF(96,96);
        ClientSize=new Size(452,492);FormBorderStyle=FormBorderStyle.FixedDialog;
        MaximizeBox=false;StartPosition=FormStartPosition.CenterScreen;BackColor=Color.White;
        Add(new Label(),"校园网登录",26,20,390,40).Font=new Font(Font.FontFamily,16,FontStyle.Bold);
        Add(new Label(),"连接前请先退出锐捷。仅保存账号不会断网。",28,65,400,28);
        Add(new Label(),"账号",28,109,60,30);Add(user,"",90,105,330,32);
        Add(new Label(),"密码",28,156,60,30);Add(pass,"",90,152,330,32);
        pass.UseSystemPasswordChar=true;
        var show=Add(new CheckBox(),"显示密码",90,188,150,28);
        show.CheckedChanged+=delegate{pass.UseSystemPasswordChar=!show.Checked;};
        Add(status,"",28,228,400,58);
        Add(save,"仅保存",28,294,110,44); Add(remove,"清除凭据",148,294,110,44);
        Add(connect,"保存并连接",268,294,152,44);
        connect.FlatStyle=FlatStyle.Flat;connect.BackColor=Color.FromArgb(16,92,160);connect.ForeColor=Color.White;
        Add(new Label(),"账号和密码保存在 Windows 凭据管理器中。",28,350,410,28).ForeColor=Color.DimGray;
        var auto=Add(new CheckBox(),"连接时自动处理 Windows 有线认证冲突",28,382,400,30);
        auto.Checked=WiredAuth.Enabled;
        auto.CheckedChanged+=delegate{
            try{WiredAuth.SetAuto(auto.Checked);Report(auto.Checked?"下次启动连接时将自动检测冲突。":"已关闭自动修复，不更改当前网卡设置。",false);}
            catch{Report("保存选项失败，请检查用户目录。",true);}
        };
        var inspect=Add(new Button(),"检查认证冲突",28,427,165,40);
        var restore=Add(new Button(),"恢复 Windows 自动认证",203,427,217,40);
        inspect.Click+=delegate{Report(WiredAuth.Check(false),false);};
        restore.Click+=delegate{
            if(MessageBox.Show(this,"将重新开启 Realtek 网卡的 Windows 有线自动认证，并关闭本软件的自动修复。这可能造成断网。确定继续吗？","恢复系统认证",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
            var result=WiredAuth.Restore();
            auto.Checked=WiredAuth.Enabled;
            Report(result,false);
        };
        user.TextChanged+=delegate{UpdateText();};pass.TextChanged+=delegate{UpdateText();};
        save.Click+=delegate{Run(false);};connect.Click+=delegate{Run(true);};
        remove.Click+=delegate{
            if(MessageBox.Show(this,"删除此程序已保存的账号和密码？","清除凭据",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
            if(!CredDeleteW(Key,1,0)&&Marshal.GetLastWin32Error()!=1168){Report("无法清除凭据。",true);return;}
            user.Clear();pass.Clear();Report("已清除凭据。",false);UpdateText();
        };
        Shown+=delegate{UpdateText();user.Focus();};
    }
    bool empty {get{return user.Text.Length==0&&pass.Text.Length==0;}}
    void UpdateText(){
        connect.Text="保存并连接";
        if(!empty){Report("",false);return;}
        try{if(Exists(Key)){connect.Text="使用已存账号连接";Report("已有凭据，可直接连接。填写新账号和密码可更新。",false);}
            else Report("请输入校园网账号和密码，支持粘贴。",false);}
        catch(Exception e){Report(e.Message,true);}
    }
    void Run(bool start){
        try{
            if(!start||!empty){
                Save(Key,user.Text.Trim(),pass.Text);
                pass.Clear();user.Clear();UpdateText();Report("已保存。下次可直接使用已存账号连接。",false);
            }
            if(!start)return;
            if(!Exists(Key))throw new Exception("请先输入账号和密码。");
            if(Process.GetProcessesByName("8021x").Length>0)throw new Exception("锐捷仍在运行，请退出锐捷后再点连接。");
            if(Process.GetProcessesByName("Mentorust").Length>0)throw new Exception("客户端已运行，请勿重复连接。");
            string path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"MentorustSilent.exe");
            Process.Start(path);Report("已交给后台自动连接，关闭本窗口不影响联网。",false);
        }catch(Exception e){Report(e.Message,true);}
    }
    [STAThread] static int Main(string[] args){
        Application.EnableVisualStyles();
        if(args.Length==1&&args[0]=="test"){
            string key="Mentorust/Test/"+Guid.NewGuid();
            try{using(var f=new Login()){
                f.user.Text="测试";f.pass.Text="a 密码%";
                if(!f.pass.UseSystemPasswordChar)return 2;
                Save(key,f.user.Text,f.pass.Text);
                IntPtr ptr;if(!CredReadW(key,1,0,out ptr))return 3;
                try{var c=(Credential)Marshal.PtrToStructure(ptr,typeof(Credential));
                    if(c.user!=f.user.Text||Marshal.PtrToStringUni(c.data,(int)c.size/2)!=f.pass.Text)return 4;
                }finally{CredFree(ptr);}
            }}finally{CredDeleteW(key,1,0);}
            return Exists(key)?5:0;
        }
        Application.Run(new Login());return 0;
    }
}
