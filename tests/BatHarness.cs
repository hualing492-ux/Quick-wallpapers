using System;
using System.IO;
using QuickWallpapers;
class BatHarness {
    static int Main(string[] args) {
        try {
            GenerationRequest r = new GenerationRequest();
            r.WorkingImagePath = args[0];
            r.Extension = Path.GetExtension(args[0]);
            r.Mode = args[1] == "small" ? WallpaperMode.Embedded : WallpaperMode.External;
            r.Scope = args.Length > 3 && args[3] == "all" ? DisplayScope.AllDisplays : DisplayScope.PrimaryOnly;
            r.OutputRoot = args[2];
            GenerationResult g = BatGenerator.Generate(r);
            Console.WriteLine(g.FolderPath);
            Console.WriteLine(g.BatPath);
            foreach (GeneratedFile f in g.Files) Console.WriteLine(f.Name + "|" + f.Size);
            return 0;
        } catch (Exception e) { Console.Error.WriteLine(e.ToString()); return 1; }
    }
}
