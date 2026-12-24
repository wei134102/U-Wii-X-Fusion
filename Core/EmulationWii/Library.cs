using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace U_Wii_X_Fusion.Core.EmulationWii
{
    /// <summary>Independent Emulation Wii SD tree; never edits launcher catalogs or marks.</summary>
    public sealed class Library
    {
        private static readonly StringComparer IgnoreCase = StringComparer.OrdinalIgnoreCase;
        private static readonly HashSet<string> Bios = new HashSet<string>(
            "pgm pgm2 neogeo neocd qsound qsound_hle cchip isgsm skns konamigx decocass stvbios awbios naomi".Split(' '), IgnoreCase);
        private static readonly Dictionary<string, string> ConsoleExtensions = new Dictionary<string, string>(IgnoreCase)
        {
            {"nes","FC:.nes"}, {"snes","SFC:.sfc .smc"}, {"gba","GBA:.gba .zip"},
            {"md","MD:.md .smd .bin .gen .zip"}, {"pce","PCE:.pce .sgx .zip"},
            {"sms","SMS:.sms .zip"}, {"gg","GG:.gg .zip"}, {"gb","GB:.gb .dmg .zip"},
            {"gbc","GBC:.gbc .cgb .zip"}, {"s32x","S32X:.32x .bin .zip"},
            {"ngp","NGP:.ngp .ngc .zip"}, {"lynx","LYNX:.lnx .zip"}, {"ws","WS:.ws .wsc .zip"},
            {"vb","VB:.vb .vboy .zip"}, {"fds","FDS:.fds .zip"}
        };
        public string Root { get; private set; }
        public string Roms { get; private set; }
        public string AppFolder { get; private set; }
        public string Covers { get; private set; }

        public static Library Open(string selection)
        {
            var root = Path.GetFullPath(selection);
            var folder = new DirectoryInfo(root);
            if (IgnoreCase.Equals(folder.Name, "roms") && folder.Parent != null) root = folder.Parent.FullName;
            else if (IgnoreCase.Equals(folder.Name, "emulation_wii") && folder.Parent != null
                && IgnoreCase.Equals(folder.Parent.Name, "apps") && folder.Parent.Parent != null)
                root = folder.Parent.Parent.FullName;
            if (!Directory.Exists(root) || (File.GetAttributes(root)&FileAttributes.ReparsePoint)!=0)
                throw new InvalidDataException("Select a physical SD directory, not a link/junction.");
            var result = new Library { Root = root };
            result.Roms = Under(root, "roms");
            result.AppFolder = Under(root, "apps/emulation_wii");
            result.Covers = Under(result.AppFolder, "covers");
            if (!Directory.Exists(result.Roms) || !Directory.Exists(result.AppFolder)
                || (!File.Exists(Under(result.AppFolder, "frontend.dol")) && !File.Exists(Under(result.AppFolder, "boot.dol"))
                    && !File.Exists(Under(result.AppFolder, "catalog.tsv"))))
                throw new InvalidDataException("Choose an Emulation Wii SD root, its roms folder, or apps/emulation_wii.");
            return result;
        }

        // Use the drive-relative ROM identity, including extension and every directory.
        public static string Under(string root, string relative)
        {
            root = Path.GetFullPath(root);
            relative = relative.Replace('\\', '/');
            if (relative.Length == 0 || Encoding.UTF8.GetByteCount(relative) > 500)
                throw new InvalidDataException("Invalid relative path.");
            string path = root;
            foreach (var part in relative.Split('/'))
            {
                var first = part.Split('.')[0];
                if (part.Length == 0 || part == "." || part == ".." || part.EndsWith(" ") || part.EndsWith(".")
                    || part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
                    || new[]{"CON","PRN","AUX","NUL","COM1","COM2","COM3","COM4","COM5","COM6","COM7","COM8","COM9",
                        "LPT1","LPT2","LPT3","LPT4","LPT5","LPT6","LPT7","LPT8","LPT9"}.Contains(first, IgnoreCase))
                    throw new InvalidDataException("Invalid relative path: " + relative);
                path = Path.Combine(path, part);
                if ((File.Exists(path) || Directory.Exists(path)) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidDataException("Links/junctions are not valid SD paths: " + path);
            }
            return path;
        }

        public string CoverPath(string rom) { return Under(Covers, rom + ".gx"); }
        public string RomPath(string rom) { return Under(Roms, rom); }

        private static IEnumerable<string> Files(string root, int depth)
        {
            if (!Directory.Exists(root)) yield break;
            foreach (string path in Directory.EnumerateFiles(root))
                if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0) yield return path;
            if (depth <= 0) yield break;
            foreach (string dir in Directory.EnumerateDirectories(root))
                if ((File.GetAttributes(dir) & FileAttributes.ReparsePoint) == 0)
                    foreach (string path in Files(dir, depth - 1)) yield return path;
        }

        private static string Relative(string root, string file)
        {
            return file.Substring(root.TrimEnd(Path.DirectorySeparatorChar).Length + 1).Replace('\\','/');
        }

        private static string InferSystem(string relative)
        {
            var parts = relative.Split('/');
            string folder = parts[0], ext = Path.GetExtension(relative), rule;
            if (ConsoleExtensions.TryGetValue(folder, out rule))
            {
                var fields = rule.Split(':');
                return fields[1].Split(' ').Contains(ext, IgnoreCase) ? fields[0] : null;
            }
            if (IgnoreCase.Equals(ext,".nes")) return "FC";
            if (IgnoreCase.Equals(ext,".sfc") || IgnoreCase.Equals(ext,".smc")) return "SFC";
            if (IgnoreCase.Equals(ext,".gba")) return "GBA";
            if (!IgnoreCase.Equals(ext,".zip")) return null;
            switch (folder.ToLowerInvariant())
            {
                case "pgm": case "pgm_batch_test": return "PGM";
                case "psikyo": return "PSIKYO";
                case "cps": return "CPS";
                case "neogeo": return "NEOGEO";
                case "mame2003": case "mame2003plus": return "MAME";
                case "fbneo_other": return "FBNEO";
                case "cave_cv1000": return "CV1000";
                default: return null;
            }
        }

        private sealed class Metadata
        {
            public string System, Title, Note, Aliases;
        }

        private Dictionary<string, Metadata> MetadataIndex()
        {
            var result = new Dictionary<string, Metadata>(IgnoreCase);
            // Cache contains scanned entries; base catalog contains curated metadata.
            foreach (string name in new[]{"scan-cache.tsv","catalog.tsv"})
            {
                string path = Under(AppFolder, name);
                if (!File.Exists(path)) continue;
                using (var reader = new StreamReader(path, Encoding.UTF8, true))
                {
                    string header = reader.ReadLine() ?? "";
                    if (header != "EMULATION_WII_V1" && !header.StartsWith("EWCACHE1\t", StringComparison.Ordinal))
                        continue;
                    string line;
                    while ((line = reader.ReadLine()) != null)
                    {
                        var c = line.Split('\t');
                        if (c.Length < 8 || string.IsNullOrEmpty(c[7])) continue;
                        result[c[7].Replace('\\','/')] = new Metadata { System=c[0], Title=c[1], Note=c[2], Aliases=string.Join(" ",c[3],c[4],c[5],c[6]) };
                    }
                }
            }
            return result;
        }

        private Dictionary<string, Metadata> AuditTitles()
        {
            var result=new Dictionary<string, Metadata>(IgnoreCase);
            var path=Under(AppFolder,"arcade-title-audit.tsv");
            if(!File.Exists(path))return result;
            using(var reader=new StreamReader(path,Encoding.UTF8,true))
            {
                if(reader.ReadLine()!="system\trom\ttitle\tsource")return result;
                string line;
                while((line=reader.ReadLine())!=null)
                {
                    var c=line.Split('\t');
                    if(c.Length<4 || string.IsNullOrWhiteSpace(c[2]))continue;
                    result[c[1]]=new Metadata{System=c[0],Title=c[2],Note="参考名称 · 待 Wii 扫描",Aliases=""};
                }
            }
            return result;
        }

        private static string DisplaySystem(string system, string relative)
        {
            if(system=="M92" && relative.StartsWith("fbneo_other/",StringComparison.OrdinalIgnoreCase))return "FBNEO";
            return system=="M92"?"MAME / M92":system;
        }
        public sealed class Rom
        {
            public string Relative { get; internal set; }
            public string Title { get; internal set; }
            public string System { get; internal set; }
            public string Note { get; internal set; }
            public string Aliases { get; internal set; }
            public string Cover { get; internal set; }
            public string Art { get; set; }
            public string Match { get; set; }
            public bool Catalogued { get; internal set; }
            public string CatalogState { get { return Catalogued ? "已收录" : "待 Wii 扫描"; } }
            public string CoverState { get; private set; }
            internal void RefreshCover()
            {
                try { CoverState = File.Exists(Cover) ? (new FileInfo(Cover).Length==GxCover.Length?"GX":"异常") : "缺图"; }
                catch (IOException) { CoverState="异常"; }
                catch (UnauthorizedAccessException) { CoverState="异常"; }
            }
        }

        public List<Rom> Scan()
        {
            var metadata = MetadataIndex();
            var audit = AuditTitles();
            // A title in the audit table is advisory only: it isn't proof of a loaded/valid game.
            var fallback = metadata.Concat(audit).Where(kv=>!string.IsNullOrEmpty(kv.Value.Title))
                .GroupBy(kv=>DisplaySystem(kv.Value.System,kv.Key)+"|"+Path.GetFileName(kv.Key),IgnoreCase)
                .Where(g=>g.Select(v=>v.Value.Title).Distinct(IgnoreCase).Count()==1)
                .ToDictionary(g=>g.Key,g=>g.First().Value.Title,IgnoreCase);
            var rows = new List<Rom>();
            var identities=new HashSet<string>(IgnoreCase);
            foreach (var f in Files(Roms, 5))
            {
                var relative = Relative(Roms, f);
                if (Bios.Contains(Path.GetFileNameWithoutExtension(f)) || new FileInfo(f).Length == 0) continue;
                Metadata m;
                bool known = metadata.TryGetValue(relative, out m);
                var system = known ? m.System : InferSystem(relative);
                if (string.IsNullOrEmpty(system)) continue;
                if (!identities.Add(relative))throw new InvalidDataException("ROM path case collision: "+relative);
                if(!known)
                {
                    Metadata audited;string title;
                    if(audit.TryGetValue(relative,out audited)){m=audited;system=audited.System;}
                    else if(new[]{"PGM","PSIKYO","CPS","NEOGEO","MAME","FBNEO"}.Contains(system,IgnoreCase) &&
                        fallback.TryGetValue(system+"|"+Path.GetFileName(relative),out title))
                        m=new Metadata{Title=title,Note="同机种同名参考 · 待 Wii 扫描",Aliases=""};
                }
                system=DisplaySystem(system,relative);
                string cover;
                try { cover = CoverPath(relative); } catch (InvalidDataException) { continue; }
                var row=new Rom{Relative=relative,Title=m!=null && !string.IsNullOrWhiteSpace(m.Title)?m.Title:Path.GetFileNameWithoutExtension(f),
                    System=system,Note=m!=null?m.Note:"",Aliases=m!=null?m.Aliases:"",Catalogued=known,Cover=cover,Match=""};
                row.RefreshCover();rows.Add(row);
            }
            return rows.OrderBy(r=>r.System,IgnoreCase).ThenBy(r=>r.Relative,IgnoreCase).ToList();
        }

        public sealed class ArtworkIndex
        {
            private readonly Dictionary<string,HashSet<string>> exact = new Dictionary<string,HashSet<string>>(IgnoreCase);
            private readonly Dictionary<string,HashSet<string>> shortNames = new Dictionary<string,HashSet<string>>(IgnoreCase);
            private static void Add(Dictionary<string,HashSet<string>> index,string key,string file)
            {
                HashSet<string> values;
                if (!index.TryGetValue(key,out values)) index[key]=values=new HashSet<string>(IgnoreCase);
                values.Add(file);
            }
            public ArtworkIndex(string folder)
            {
                folder=Path.GetFullPath(folder);
                foreach(var f in Files(folder,16))
                {
                    if (!new[]{".png",".jpg",".jpeg",".bmp",".gx"}.Contains(Path.GetExtension(f),IgnoreCase)) continue;
                    string rel=Relative(folder,f);
                    string key=rel.Substring(0,rel.Length-Path.GetExtension(rel).Length);
                    Add(exact,key,f);
                    Add(shortNames,Path.GetFileName(key),f);
                }
            }
            private static IEnumerable<string> Hits(Dictionary<string,HashSet<string>> index,string key)
            {
                HashSet<string> values;
                return index.TryGetValue(key,out values) ? (IEnumerable<string>)values : Enumerable.Empty<string>();
            }
            public void MatchAll(List<Rom> rows)
            {
                var counts = rows.GroupBy(r=>Path.GetFileNameWithoutExtension(r.Relative),IgnoreCase)
                    .ToDictionary(g=>g.Key,g=>g.Count(),IgnoreCase);
                foreach (var row in rows)
                {
                    var rel = row.Relative;
                    var stem = rel.Substring(0,rel.Length-Path.GetExtension(rel).Length);
                    var name = Path.GetFileName(stem);
                    var found = Hits(exact,rel).Concat(Hits(exact,stem)).Distinct(IgnoreCase).ToArray();
                    if (found.Length==0)
                    {
                        var shortHits=Hits(shortNames,Path.GetFileName(rel)).Concat(Hits(shortNames,name)).Distinct(IgnoreCase).ToArray();
                        if (shortHits.Length>0 && counts[name]>1)
                        { row.Art=null;row.Match="同名 ROM，须手动";continue; }
                        found=shortHits;
                    }
                    row.Art=found.Length==1?found[0]:null;
                    row.Match=found.Length==1?"已匹配":found.Length>1?"多个候选":"未匹配";
                }
            }
        }

        /// <summary>Copy a local ROM into the selected existing ROM subfolder, without replacing files.
        /// The folder route matters: arcade clone/BIOS/driver compatibility is not inferred.</summary>
        public string ImportRom(string source, string folder)
        {
            var name = Path.GetFileName(source);
            var relative = folder.TrimEnd('/','\\').Replace('\\','/') + "/" + name;
            if (Bios.Contains(Path.GetFileNameWithoutExtension(name)) || InferSystem(relative)==null)
                throw new InvalidDataException("Unsupported ROM extension/folder or BIOS file.");
            var destination=RomPath(relative);
            if (!Directory.Exists(Path.GetDirectoryName(destination)))
                throw new DirectoryNotFoundException(Path.GetDirectoryName(destination));
            if (new FileInfo(source).Length<=0) throw new InvalidDataException("Empty ROM.");
            if (IgnoreCase.Equals(Path.GetExtension(source),".zip"))
            {
                using (var stream=File.OpenRead(source))
                    if (stream.ReadByte()!=0x50||stream.ReadByte()!=0x4b||stream.ReadByte()!=3||stream.ReadByte()!=4)
                        throw new InvalidDataException("Invalid ZIP signature.");
            }
            var temporary=destination+".import-"+Guid.NewGuid().ToString("N")+".tmp";
            try { File.Copy(source,temporary,false); File.Move(temporary,destination); }
            finally { if(File.Exists(temporary)) File.Delete(temporary); }
            return relative;
        }

        public void SaveCover(Rom rom, string source, bool replace)
        {
            string destination=CoverPath(rom.Relative);
            if (!File.Exists(RomPath(rom.Relative))) throw new FileNotFoundException("ROM no longer exists.",rom.Relative);
            GxCover.Write(destination,GxCover.FromFile(source),replace);
            rom.RefreshCover();
        }

        public string Configuration()
        {
            var path=Under(AppFolder,"emulators.cfg");
            var cores=Under(AppFolder,"cores");
            var configured=File.Exists(path)?File.ReadAllText(path,Encoding.UTF8):"(no emulators.cfg)";
            var installed=Directory.Exists(cores)?Directory.EnumerateDirectories(cores)
                .Where(p=>(File.GetAttributes(p)&FileAttributes.ReparsePoint)==0 && File.Exists(Path.Combine(p,"boot.dol")))
                .Select(Path.GetFileName).OrderBy(s=>s,IgnoreCase):Enumerable.Empty<string>();
            return "cores/*/boot.dol\r\n"+string.Join("\r\n",installed)+"\r\n\r\nemulators.cfg\r\n"+configured;
        }
    }

    /// <summary>Emulation Wii raw GX RGBA8: 4x4 tiles, AR plane then GB plane.
    /// Matches tools/texture.py's byte layout, preserving aspect ratio and alpha.</summary>
    public static class GxCover
    {
        public const int Width=160, Height=208, Length=Width*Height*4;
        public static byte[] Encode(byte[] bgra)
        {
            if (bgra.Length!=Length) throw new ArgumentException("Invalid BGRA canvas.");
            var gx=new byte[Length];int tile=0;
            for(int y=0;y<Height;y+=4) for(int x=0;x<Width;x+=4)
            {
                for(int dy=0;dy<4;dy++) for(int dx=0;dx<4;dx++)
                {
                    int p=((y+dy)*Width+x+dx)*4, i=(dy*4+dx)*2;
                    gx[tile+i]=bgra[p+3];gx[tile+i+1]=bgra[p+2];
                    gx[tile+32+i]=bgra[p+1];gx[tile+33+i]=bgra[p];
                }
                tile+=64;
            }
            return gx;
        }
        public static byte[] Decode(byte[] gx)
        {
            if(gx.Length!=Length) throw new InvalidDataException("GX must be 133120 bytes.");
            var bgra=new byte[Length];int tile=0;
            for(int y=0;y<Height;y+=4) for(int x=0;x<Width;x+=4)
            {
                for(int dy=0;dy<4;dy++) for(int dx=0;dx<4;dx++)
                {
                    int p=((y+dy)*Width+x+dx)*4,i=(dy*4+dx)*2;
                    bgra[p+3]=gx[tile+i];bgra[p+2]=gx[tile+i+1];
                    bgra[p+1]=gx[tile+32+i];bgra[p]=gx[tile+33+i];
                }
                tile+=64;
            }
            return bgra;
        }
        public static BitmapSource Preview(byte[] gx)
        {
            var image=BitmapSource.Create(Width,Height,96,96,PixelFormats.Bgra32,null,Decode(gx),Width*4);
            image.Freeze(); return image;
        }
        public static byte[] FromFile(string file)
        {
            var info=new FileInfo(file);
            if (info.Length<=0 || info.Length>16*1024*1024) throw new InvalidDataException("Image exceeds 16 MiB or is empty.");
            if(string.Equals(info.Extension,".gx",StringComparison.OrdinalIgnoreCase))
            {
                if(info.Length!=Length) throw new InvalidDataException("GX must be 133120 bytes.");
                return File.ReadAllBytes(file);
            }
            using(var image=System.Drawing.Image.FromFile(file))
            {
                if((long)image.Width*image.Height>16000000) throw new InvalidDataException("Image exceeds 16 megapixels.");
                if(image.PropertyIdList.Contains(0x112))
                {
                    var property=image.GetPropertyItem(0x112);
                    int orientation=property.Value.Length>=2?BitConverter.ToUInt16(property.Value,0):1;
                    var rotations=new[]{RotateFlipType.RotateNoneFlipNone,RotateFlipType.RotateNoneFlipNone,RotateFlipType.RotateNoneFlipX,
                        RotateFlipType.Rotate180FlipNone,RotateFlipType.Rotate180FlipX,RotateFlipType.Rotate90FlipX,
                        RotateFlipType.Rotate90FlipNone,RotateFlipType.Rotate270FlipX,RotateFlipType.Rotate270FlipNone};
                    if(orientation>=2 && orientation<=8) image.RotateFlip(rotations[orientation]);
                }
                using(var canvas=new Bitmap(Width,Height,System.Drawing.Imaging.PixelFormat.Format32bppArgb))
                {
                    var scale=Math.Min((double)Width/image.Width,(double)Height/image.Height);
                    int w=Math.Max(1,(int)Math.Round(image.Width*scale)),h=Math.Max(1,(int)Math.Round(image.Height*scale));
                    using(var graphics=Graphics.FromImage(canvas))
                    using(var wrap=new ImageAttributes())
                    {
                        graphics.Clear(System.Drawing.Color.Transparent);
                        graphics.CompositingMode=CompositingMode.SourceCopy;
                        graphics.InterpolationMode=InterpolationMode.HighQualityBicubic;
                        graphics.PixelOffsetMode=PixelOffsetMode.HighQuality;
                        wrap.SetWrapMode(WrapMode.TileFlipXY);
                        graphics.DrawImage(image,new Rectangle((Width-w)/2,(Height-h)/2,w,h),0,0,image.Width,image.Height,GraphicsUnit.Pixel,wrap);
                    }
                    var locked=canvas.LockBits(new Rectangle(0,0,Width,Height),ImageLockMode.ReadOnly,System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                    try
                    {
                        var data=new byte[Length];
                        for(int y=0;y<Height;y++) System.Runtime.InteropServices.Marshal.Copy(IntPtr.Add(locked.Scan0,y*locked.Stride),data,y*Width*4,Width*4);
                        // Match transparent black padding regardless of GDI+ Transparent's RGB.
                        for(int p=0;p<data.Length;p+=4) if(data[p+3]==0) data[p]=data[p+1]=data[p+2]=0;
                        return Encode(data);
                    }
                    finally {canvas.UnlockBits(locked);}
                }
            }
        }
        public static void Write(string destination,byte[] gx,bool replace)
        {
            if(gx.Length!=Length) throw new InvalidDataException("GX must be 133120 bytes.");
            Directory.CreateDirectory(Path.GetDirectoryName(destination));
            var tmp=destination+".tmp-"+Guid.NewGuid().ToString("N");
            try
            {
                File.WriteAllBytes(tmp,gx);
                if(replace && File.Exists(destination))
                {
                    // Same-volume renames work on FAT32, unlike relying on ReplaceFile semantics.
                    // Keep the old image as a unique backup, including when the second move fails.
                    var backup=destination+".bak-"+Guid.NewGuid().ToString("N");
                    File.Move(destination,backup);
                    try {File.Move(tmp,destination);}
                    catch
                    {
                        if(!File.Exists(destination))
                        {
                            try {File.Move(backup,destination);}
                            catch(IOException) {throw new IOException("Cover replacement failed; original is preserved at "+backup);}
                            catch(UnauthorizedAccessException) {throw new IOException("Cover replacement failed; original is preserved at "+backup);}
                        }
                        throw;
                    }
                }
                else File.Move(tmp,destination); // never overwrite
            }
            finally { if(File.Exists(tmp)) File.Delete(tmp); }
        }
    }
}
