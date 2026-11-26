using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

sealed class PetSettings : Form {
    public PetProfile Edited {get;private set;}
    public PetSettings(PetProfile current) {
        Edited=new PetProfile{Name=current.Name,Avatar=current.Avatar};
        Text="写作伙伴设置";ClientSize=new Size(370,228);FormBorderStyle=FormBorderStyle.FixedDialog;
        StartPosition=FormStartPosition.CenterScreen;TopMost=true;MinimizeBox=false;MaximizeBox=false;
        Font=new Font("Microsoft YaHei UI",9);BackColor=Color.FromArgb(255,248,252);
        var picture=new PictureBox{Left=18,Top=18,Width=68,Height=68,SizeMode=PictureBoxSizeMode.Zoom,Image=Edited.Picture()};
        var name=new TextBox{Left=105,Top=43,Width=232,MaxLength=16,Text=current.Name};
        var avatar=new Button{Left=14,Top=94,Width=82,Text="更换头像"};
        var login=new Button{Left=105,Top=94,Width=137,Text="连接我的 Codex"};
        var message=new Label{Left=17,Top=133,Width=335,Height=43,Text="GPT 润色通过本机 Codex 登录。开启后，刚写完的句子会发送给 Codex。"};
        var save=new Button{Left=258,Top=183,Width=81,Text="保存"};
        Controls.AddRange(new Control[]{picture,new Label{Left=105,Top=18,Width=232,Text="宠物名字"},name,avatar,login,message,save});
        avatar.Click+=(s,e)=>{
            using(var picker=new OpenFileDialog{Filter="头像图片|*.png;*.jpg;*.jpeg;*.bmp",CheckFileExists=true}) {
                if(picker.ShowDialog(this)!=DialogResult.OK)return;
                try{Edited.Avatar=PetProfile.Import(picker.FileName);var old=picture.Image;picture.Image=Edited.Picture();old.Dispose();}
                catch(Exception){message.Text="图片无法读取，请选择小于 8 MB 的 PNG、JPEG 或 BMP 文件。";}
            }
        };
        login.Click+=(s,e)=>{
            try {
                var cli=RuntimePaths.Codex();
                Process.Start(new ProcessStartInfo(cli,"login"){UseShellExecute=true,WorkingDirectory=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)});
                message.Text="请在 Codex 打开的官方登录流程中完成授权，然后回到浮窗开启 GPT。";
            } catch(Exception){message.Text="未能启动 Codex。请安装官方 Codex CLI 或桌面版后重试。";}
        };
        save.Click+=(s,e)=>{
            if(string.IsNullOrWhiteSpace(name.Text)){message.Text="请输入宠物名字，例如「偶偶」。";return;}
            Edited.Name=name.Text.Trim();
            try{Edited.Save(PetProfile.Folder);DialogResult=DialogResult.OK;}
            catch(Exception){message.Text="无法保存本机设置，请检查用户目录的写入权限。";}
        };
        AcceptButton=save;FormClosed+=(s,e)=>picture.Image.Dispose();
    }
}
