using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
class PetTests {
    [STAThread] static void Main() {
        string folder=Path.Combine(Path.GetTempPath(),"WritingPet-test-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        string picture=Path.Combine(folder,"avatar.png");
        try {
            if(PetProfile.Load(folder).Title!="偶偶写作") throw new Exception("Unexpected first-run title.");
            using(var img=new Bitmap(20,30)) {
                img.SetPixel(10,15,Color.Red);img.Save(picture,ImageFormat.Png);
            }
            var profile=new PetProfile{Name="花花",Avatar=PetProfile.Import(picture)};
            profile.Save(folder);
            File.Delete(picture);
            var loaded=PetProfile.Load(folder);
            using(var icon=loaded.Picture()) {
                if(loaded.Title!="花花写作" || icon.Size!=new Size(96,96) || icon.GetPixel(48,48).A==0) throw new Exception("Profile or avatar did not persist.");
            }
            profile.Name="星星";profile.Save(folder);
            if(PetProfile.Load(folder).Title!="星星写作") throw new Exception("Profile update failed.");
            Console.WriteLine("Pet name, avatar and profile updates passed.");
        } finally {
            if(File.Exists(picture)) File.Delete(picture);
            string settings=Path.Combine(folder,"pet.json");
            if(File.Exists(settings)) File.Delete(settings);
            Directory.Delete(folder);
        }
    }
}
