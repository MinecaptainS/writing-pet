using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
class PetTests {
    [STAThread] static void Main() {
        string folder=Path.Combine(Path.GetTempPath(),"WritingPet-test-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        string picture=Path.Combine(folder,"avatar.png");
        try {
            var history=new SuggestionHistory();
            var entries=Enumerable.Range(1,10).Select(i=>new Hint{kind=i%2==0?"拼写建议":"GPT 润色",before="draft"+i,after="revision"+i}).ToArray();
            history.AddRange(entries.Take(5),int.MaxValue);
            history.AddRange(new[]{entries[2],entries[5]},int.MaxValue);
            if(!history.ToArray().SequenceEqual(entries.Skip(1).Take(5))) throw new Exception("Mixed-source FIFO or duplicate handling failed.");
            history.AddRange(entries.Skip(6),2);
            if(!history.ToArray().SequenceEqual(entries.Skip(3).Take(5))) throw new Exception("Two-item update failed.");
            history.AddRange(entries,int.MaxValue);
            if(history.Count!=5 || history.ToArray().Last()!=entries[9]) throw new Exception("Large batch exceeded limit.");
            Console.WriteLine("Mixed-source five-slot limit and FIFO eviction passed.");
            PolishPolicyTests.Run();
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
