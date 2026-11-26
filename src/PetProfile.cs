using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Web.Script.Serialization;

public class PetProfile {
    public string Name { get; set; }
    public string Avatar { get; set; }
    public PetProfile() { Name="小橘"; }
    public string Title { get { return Name+"写作"; } }
    internal static readonly string Folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"WritingPet");
    internal static PetProfile Load(string folder) {
        try {
            var profile=new JavaScriptSerializer().Deserialize<PetProfile>(File.ReadAllText(Path.Combine(folder,"pet.json")));
            if(profile!=null && !string.IsNullOrWhiteSpace(profile.Name) && profile.Name.Length<=16) {
                using(profile.Picture()) return profile;
            }
        } catch(IOException) {} catch(ArgumentException) {} catch(FormatException) {} catch(InvalidOperationException) {}
        return new PetProfile();
    }
    internal void Save(string folder) {
        Directory.CreateDirectory(folder);
        string file=Path.Combine(folder,"pet.json"), temp=Path.Combine(folder,Guid.NewGuid()+".tmp");
        try {
            File.WriteAllText(temp,new JavaScriptSerializer().Serialize(new {Name=Name,Avatar=Avatar}));
            if(File.Exists(file)) File.Replace(temp,file,null); else File.Move(temp,file);
        } finally { if(File.Exists(temp)) File.Delete(temp); }
    }
    internal static string Import(string path) {
        if(new FileInfo(path).Length>8*1024*1024) throw new InvalidDataException("请选择小于 8 MB 的头像。");
        using(var image=Image.FromFile(path))
        using(var square=new Bitmap(96,96))
        using(var g=Graphics.FromImage(square))
        using(var output=new MemoryStream()) {
            int side=Math.Min(image.Width,image.Height);
            g.InterpolationMode=InterpolationMode.HighQualityBicubic;
            g.DrawImage(image,new Rectangle(0,0,96,96),new Rectangle((image.Width-side)/2,(image.Height-side)/2,side,side),GraphicsUnit.Pixel);
            square.Save(output,ImageFormat.Png);
            return Convert.ToBase64String(output.ToArray());
        }
    }
    internal Bitmap Picture() {
        if(!string.IsNullOrEmpty(Avatar)) {
            using(var stream=new MemoryStream(Convert.FromBase64String(Avatar)))
            using(var img=Image.FromStream(stream)) return new Bitmap(img);
        }
        var cat=new Bitmap(96,96);
        using(var g=Graphics.FromImage(cat))
        using(var fur=new SolidBrush(Color.FromArgb(233,169,106)))
        using(var face=new Pen(Color.FromArgb(78,53,48),3)) {
            g.SmoothingMode=SmoothingMode.AntiAlias;
            g.FillPolygon(fur,new[]{new Point(12,48),new Point(15,8),new Point(43,31)});
            g.FillPolygon(fur,new[]{new Point(53,31),new Point(81,8),new Point(84,48)});
            g.FillEllipse(fur,9,24,78,63);
            g.FillEllipse(Brushes.SaddleBrown,29,48,7,9);g.FillEllipse(Brushes.SaddleBrown,60,48,7,9);
            g.DrawLines(face,new[]{new Point(43,63),new Point(48,66),new Point(53,63)});
        }
        return cat;
    }
}
