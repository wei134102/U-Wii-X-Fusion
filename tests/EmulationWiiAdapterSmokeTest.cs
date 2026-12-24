using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Drawing.Imaging;
using U_Wii_X_Fusion.Core.EmulationWii;

public static class EmulationWiiAdapterSmokeTest
{
    private static int count;
    private static void Check(bool condition,string label)
    { if(!condition)throw new Exception("FAIL: "+label);count++;Console.WriteLine("PASS: "+label); }
    private static bool Throws(Action action) { try{action();return false;}catch{return true;} }
    public static void Run(string work)
    {
        string root=Path.Combine(work,"card"),app=Path.Combine(root,"apps","emulation_wii"),roms=Path.Combine(root,"roms");
        Directory.CreateDirectory(app);
        Directory.CreateDirectory(Path.Combine(roms,"pgm"));
        Directory.CreateDirectory(Path.Combine(roms,"pgm","hack"));
        Directory.CreateDirectory(Path.Combine(roms,"gba"));
        Directory.CreateDirectory(Path.Combine(roms,"fbneo_other","sega"));
        Directory.CreateDirectory(Path.Combine(roms,"mame2003"));
        File.WriteAllText(Path.Combine(app,"catalog.tsv"),"EMULATION_WII_V1\nPGM\tChinese title\tnote\t\t\tAlias\t\tpgm/demo.zip\nPGM\tGhost\t\t\t\t\t\tpgm/ghost.zip\n");
        File.WriteAllText(Path.Combine(app,"scan-cache.tsv"),"EWCACHE1\t1\nPGM\tCached title\t\t\t\t\t\tpgm/demo.zip\t1\n");
        var fakeZip=new byte[]{0x50,0x4b,3,4,1,2}; // only synthetic scan/import signature, not a playable ROM.
        foreach(var relative in new[]{"pgm/demo.zip","pgm/hack/demo.zip","pgm/pgm.zip","fbneo_other/sega/test.zip","mame2003/test2.zip","gba/my.gba"})
            File.WriteAllBytes(Path.Combine(roms,relative.Replace('/',Path.DirectorySeparatorChar)),fakeZip);
        File.WriteAllText(Path.Combine(roms,"not-a-rom.txt"),"test");
        File.WriteAllText(Path.Combine(app,"arcade-title-audit.tsv"),"system\trom\ttitle\tsource\nMAME\tmame2003/test2.zip\t\u6d4b\u8bd5\u4e2d\u6587\tlocal\n");
        var lib=Library.Open(root);
        Check(Library.Open(roms).Root==lib.Root&&Library.Open(app).Root==lib.Root,"three supported folder choices");
        Check(Throws(()=>Library.Open(work)),"invalid root rejected");
        var rows=lib.Scan();
        Check(rows.Count==5,"actual ROM files only; ghost, BIOS and text excluded");
        var original=rows.Single(x=>x.Relative=="pgm/demo.zip");
        var variant=rows.Single(x=>x.Relative=="pgm/hack/demo.zip");
        Check(original.Title=="Chinese title"&&original.Aliases.Contains("Alias")&&original.Catalogued,"catalog UTF-8 metadata precedence");
        Check(rows.Any(x=>x.System=="FBNEO")&&rows.Any(x=>x.System=="MAME"),"separate FBNeo and MAME");
        Check(rows.Single(x=>x.Relative=="mame2003/test2.zip").Title=="\u6d4b\u8bd5\u4e2d\u6587"&&!rows.Single(x=>x.Relative=="mame2003/test2.zip").Catalogued,
            "exact audit Chinese fallback is advisory only");
        Check(variant.Title=="Chinese title"&&!variant.Catalogued,"same system unique basename title advisory only");
        Check(original.Cover!=variant.Cover&&original.Cover.EndsWith("demo.zip.gx"),"path and extension preserved in GX");
        Check(Throws(()=>lib.CoverPath("../outside.zip"))&&Throws(()=>lib.CoverPath("C:/outside.zip"))&&Throws(()=>lib.CoverPath("pgm/CON.zip")),"path traversal and reserved names rejected");

        var bgra=Enumerable.Range(0,GxCover.Length).Select(i=>(byte)((i*73+11)%251)).ToArray();
        var gx=GxCover.Encode(bgra);
        Check(gx.Length==133120&&GxCover.Decode(gx).SequenceEqual(bgra),"raw GX round-trip");
        Check(gx[0]==bgra[3]&&gx[1]==bgra[2]&&gx[32]==bgra[1]&&gx[33]==bgra[0]
            &&gx[64]==bgra[19]&&gx[65]==bgra[18],"known tile AR/GB byte order");
        Check(Throws(()=>GxCover.Decode(new byte[3])),"invalid GX length rejected");
        var preview=GxCover.Preview(gx);Check(preview.IsFrozen&&preview.PixelWidth==160&&preview.PixelHeight==208,"WPF frozen GX preview");

        var artwork=Path.Combine(work,"artwork");Directory.CreateDirectory(artwork);
        var png=Path.Combine(artwork,"demo.png");
        using(var bmp=new Bitmap(80,40))
        {
            using(var g=Graphics.FromImage(bmp))g.Clear(Color.FromArgb(255,20,80,160));
            bmp.Save(png,ImageFormat.Png);
        }
        var encoded=GxCover.FromFile(png);var pixels=GxCover.Decode(encoded);
        int p=(104*160+80)*4;
        Check(pixels[p]==160&&pixels[p+1]==80&&pixels[p+2]==20&&pixels[p+3]==255&&pixels[3]==0,"contain resize with alpha padding and correct colors");
        new Library.ArtworkIndex(artwork).MatchAll(rows);
        Check(original.Art==null&&variant.Art==null,"same-stem ROM variants never share an ambiguous short-name match");
        Directory.CreateDirectory(Path.Combine(artwork,"pgm","hack"));
        File.Copy(png,Path.Combine(artwork,"pgm","hack","demo.zip.png"));
        new Library.ArtworkIndex(artwork).MatchAll(rows);
        Check(original.Art==null&&variant.Art!=null,"exact full relative filename identifies one variant");
        lib.SaveCover(variant,variant.Art,false);
        Check(File.Exists(variant.Cover)&&File.ReadAllBytes(variant.Cover).SequenceEqual(encoded)&&variant.CoverState=="GX","write exact runtime cover location");
        Check(!File.Exists(original.Cover)&&Throws(()=>lib.SaveCover(variant,png,false)),"existing cover not overwritten and original variant unaffected");
        string alternate=Path.Combine(work,"alternate.gx");File.WriteAllBytes(alternate,gx);
        lib.SaveCover(variant,alternate,true);
        Check(File.ReadAllBytes(variant.Cover).SequenceEqual(gx)&&Directory.GetFiles(Path.GetDirectoryName(variant.Cover),"*.bak-*").Any(b=>File.ReadAllBytes(b).SequenceEqual(encoded)),"explicit replacement preserves old backup via same-volume rename");
        string newRom=Path.Combine(work,"extra.gba");File.WriteAllBytes(newRom,new byte[]{1,2,3});
        Check(lib.ImportRom(newRom,"gba")=="gba/extra.gba"&&File.ReadAllBytes(lib.RomPath("gba/extra.gba")).SequenceEqual(new byte[]{1,2,3}),"safe copy into existing ROM folder");
        Check(Throws(()=>lib.ImportRom(newRom,"gba"))&&Throws(()=>lib.ImportRom(newRom,"../outside")),"ROM overwrite/traversal refused");
        Check(lib.Scan().Count==6,"rescan finds newly imported ROM");
        Check(File.ReadAllText(Path.Combine(app,"catalog.tsv")).Contains("Ghost"),"catalog not rewritten");
        Console.WriteLine("ALL "+count+" CHECKS PASSED");
    }
}
