using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using U_Wii_X_Fusion.Core.EmulationWii;

namespace U_Wii_X_Fusion
{
    public partial class EmulationWiiManagerWindow : Window
    {
        private Library library;
        private List<Library.Rom> rows = new List<Library.Rom>();
        private bool busy;
        private int previewVersion;
        public EmulationWiiManagerWindow()
        {
            InitializeComponent();
            App.FitWindowOnOpen(this);
            var icon=App.GetWindowIcon();
            if(icon!=null) Icon=icon;
            cmbPlatform.ItemsSource=new[]{"全部机种"};
            cmbPlatform.SelectedIndex=0;
            Closing+=(s,e)=>{if(busy)e.Cancel=true;};
        }

        private string ChooseFolder(string title,string initial=null)
        {
            using(var dialog=new System.Windows.Forms.FolderBrowserDialog{Description=title,ShowNewFolderButton=false})
            {
                if(Directory.Exists(initial)) dialog.SelectedPath=initial;
                return dialog.ShowDialog()==System.Windows.Forms.DialogResult.OK?dialog.SelectedPath:null;
            }
        }
        private void Fail(Exception ex) { MessageBox.Show(this,ex.Message,"Emulation Wii",MessageBoxButton.OK,MessageBoxImage.Warning); }
        private void Buttons()
        {
            bool ready=library!=null&&!busy;
            btnRoot.IsEnabled=!busy;
            btnScan.IsEnabled=btnArtwork.IsEnabled=btnConfig.IsEnabled=btnImportRom.IsEnabled=ready;
            btnExport.IsEnabled=ready && rows.Any(r=>r.Art!=null && r.CoverState=="缺图");
            var selected=dgRoms.SelectedItem as Library.Rom;
            btnSingle.IsEnabled=ready&&selected!=null;
            btnSaveCover.IsEnabled=ready&&selected!=null&&selected.Art!=null;
            btnDecode.IsEnabled=ready&&selected!=null&&selected.CoverState=="GX";
            dgRoms.IsEnabled=!busy;
            cmbPlatform.IsEnabled=txtSearch.IsEnabled=chkMissing.IsEnabled=!busy;
        }
        private void SetBusy(bool value,string status)
        {
            busy=value;txtStatus.Text=status;Buttons();
        }
        private async void ChooseRoot(object s,RoutedEventArgs e)
        {
            string path=ChooseFolder("选择 Emulation Wii SD 根目录、SD READY、roms 或 apps/emulation_wii",library?.Root);
            if(path==null)return;
            try { var next=Library.Open(path); await Scan(next); }
            catch(Exception ex){Fail(ex);}
        }
        private async void Rescan(object s,RoutedEventArgs e) { try{await Scan(library);}catch(Exception ex){Fail(ex);} }
        private async Task Scan(Library next)
        {
            SetBusy(true,"正在扫描实际 ROM 文件，不读取游戏内容…");
            try
            {
                var scanned=await Task.Run(()=>next.Scan());
                library=next;rows=scanned;
                txtRoot.Text=library.Root;
                cmbPlatform.ItemsSource=new[]{"全部机种"}.Concat(rows.Select(r=>r.System).Distinct().OrderBy(x=>x)).ToArray();
                cmbPlatform.SelectedIndex=0;
                ApplyFilter();
                txtStatus.Text=Counts();
            }
            finally {busy=false;Buttons();}
        }
        private string Counts()
        {
            return string.Format("实际 ROM: {0} · 有 GX: {1} · 缺失/异常: {2} · 显示: {3}（目录识别不代表实体机可玩）",
                rows.Count,rows.Count(r=>r.CoverState=="GX"),rows.Count(r=>r.CoverState!="GX"),dgRoms.Items.Count);
        }
        private void FilterChanged(object s,RoutedEventArgs e)
        {
            if(dgRoms!=null&&txtSearch!=null&&cmbPlatform!=null&&chkMissing!=null) ApplyFilter();
        }
        private void ApplyFilter()
        {
            var before=(dgRoms.SelectedItem as Library.Rom)?.Relative;
            var platform=cmbPlatform.SelectedItem as string;
            var needle=txtSearch.Text.Trim();
            dgRoms.ItemsSource=rows.Where(r=>(string.IsNullOrEmpty(platform)||platform=="全部机种"||r.System==platform)
                &&(chkMissing.IsChecked!=true||r.CoverState!="GX")
                &&(needle.Length==0||string.Join(" ",r.Relative,r.Title,r.Aliases).IndexOf(needle,StringComparison.OrdinalIgnoreCase)>=0)).ToList();
            if(before!=null) dgRoms.SelectedItem=dgRoms.Items.Cast<Library.Rom>().FirstOrDefault(r=>r.Relative==before);
            if(dgRoms.SelectedIndex<0 && dgRoms.Items.Count>0) dgRoms.SelectedIndex=0;
            if(!busy)txtStatus.Text=Counts();
            Buttons();
        }
        private async void RomSelected(object s,SelectionChangedEventArgs e)
        {
            if(imgCurrent==null||imgCandidate==null)return;
            var row=dgRoms.SelectedItem as Library.Rom;
            int version=++previewVersion;
            imgCurrent.Source=imgCandidate.Source=null;
            txtTitle.Text=row?.Title??"请选择 ROM";
            if(row==null){txtInfo.Text="";Buttons();return;}
            txtInfo.Text=row.Relative+"\nGX: "+row.CoverState+"   "+row.CatalogState+"\n"+row.Note;
            try
            {
                var cover=row.CoverState=="GX"?row.Cover:null;
                var art=row.Art;
                Buttons();
                var previews=await Task.Run(()=>new[]{
                    cover!=null?GxCover.Preview(File.ReadAllBytes(cover)):null,
                    art!=null?GxCover.Preview(GxCover.FromFile(art)):null});
                if(version==previewVersion){imgCurrent.Source=previews[0];imgCandidate.Source=previews[1];}
            }
            catch(Exception ex){if(version==previewVersion)txtInfo.Text+="\n图片读取失败: "+ex.Message;}
            Buttons();
        }
        private async void MatchArtwork(object s,RoutedEventArgs e)
        {
            string folder=ChooseFolder("选择本地 PNG/JPG/BMP/GX 图片文件夹（可含 ROM 对应子目录）");
            if(folder==null)return;
            SetBusy(true,"正在建立本地图片索引…");
            try
            {
                await Task.Run(()=>new Library.ArtworkIndex(folder).MatchAll(rows));
                dgRoms.Items.Refresh();
                RomSelected(null,null);
                txtStatus.Text=Counts()+" · 图片匹配 "+rows.Count(r=>r.Art!=null)+" · 同名/歧义 "+rows.Count(r=>r.Art==null&&r.Match!="未匹配");
            }
            catch(Exception ex){Fail(ex);}
            finally{busy=false;Buttons();}
        }
        private async void ExportMissing(object s,RoutedEventArgs e)
        {
            var targets=rows.Where(r=>r.Art!=null&&r.CoverState=="缺图").ToArray();
            if(targets.Length==0)return;
            if(MessageBox.Show(this,string.Format("把 {0} 张已匹配图片转换为 GX 并写入:\n{1}\n现有封面不会覆盖。",targets.Length,library.Covers),"确认生成缺失 GX",
                MessageBoxButton.OKCancel,MessageBoxImage.Question,MessageBoxResult.Cancel)!=MessageBoxResult.OK)return;
            SetBusy(true,"正在写入缺失 GX 封面，请勿弹出存储设备…");
            var errors=new List<string>();int done=0;
            try
            {
                await Task.Run(()=>{
                    foreach(var row in targets)
                    {
                        try{library.SaveCover(row,row.Art,false);done++;}
                        catch(Exception ex){errors.Add(row.Relative+": "+ex.Message);}
                    }
                });
                ApplyFilter();
                txtStatus.Text="GX 写入成功 "+done+" / "+targets.Length+" · 失败 "+errors.Count+" · "+Counts();
                if(errors.Count>0)MessageBox.Show(this,string.Join("\n",errors.Take(10)),"未完成项目（最多前10条）",MessageBoxButton.OK,MessageBoxImage.Warning);
            }
            finally{busy=false;Buttons();}
        }
        private void ChooseSingleArtwork(object s,RoutedEventArgs e)
        {
            var row=dgRoms.SelectedItem as Library.Rom;if(row==null)return;
            var dialog=new OpenFileDialog{Filter="本地封面|*.png;*.jpg;*.jpeg;*.bmp;*.gx",Title="为 "+row.Relative+" 选择封面"};
            if(dialog.ShowDialog(this)!=true)return;
            try{var preview=GxCover.Preview(GxCover.FromFile(dialog.FileName));++previewVersion;row.Art=dialog.FileName;row.Match="手动匹配";imgCandidate.Source=preview;
                dgRoms.Items.Refresh();Buttons();}
            catch(Exception ex){Fail(ex);}
        }
        private async void SaveSelectedCover(object s,RoutedEventArgs e)
        {
            var row=dgRoms.SelectedItem as Library.Rom;if(row==null||row.Art==null)return;
            bool replace=File.Exists(row.Cover);
            if(MessageBox.Show(this,(replace?"替换现有封面？将保留旧封面备份。":"生成 GX 封面？")+"\n"+row.Cover,
                "确认写入",MessageBoxButton.OKCancel,MessageBoxImage.Question,MessageBoxResult.Cancel)!=MessageBoxResult.OK)return;
            SetBusy(true,"正在转换并写入 GX…");
            try{await Task.Run(()=>library.SaveCover(row,row.Art,replace));ApplyFilter();RomSelected(null,null);txtStatus.Text="已写入："+row.Cover;}
            catch(Exception ex){Fail(ex);}
            finally{busy=false;Buttons();}
        }
        private void DecodeSelectedCover(object s,RoutedEventArgs e)
        {
            var row=dgRoms.SelectedItem as Library.Rom;if(row==null||row.CoverState!="GX")return;
            var dialog=new SaveFileDialog{Filter="PNG 图片|*.png",FileName=Path.GetFileNameWithoutExtension(row.Relative)+".png",OverwritePrompt=true};
            if(dialog.ShowDialog(this)!=true)return;
            try
            {
                var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(GxCover.Preview(File.ReadAllBytes(row.Cover))));
                using(var file=File.Create(dialog.FileName))png.Save(file);
                txtStatus.Text="已导出 PNG："+dialog.FileName;
            }catch(Exception ex){Fail(ex);}
        }
        private async void ImportRom(object s,RoutedEventArgs e)
        {
            var row=dgRoms.SelectedItem as Library.Rom;
            string initial=row==null?library.Roms:Path.GetDirectoryName(library.RomPath(row.Relative));
            string target=ChooseFolder("选择现有 ROM 机种/核心子目录，不自动转换街机 ROM",initial);
            if(target==null)return;
            string root=library.Roms.TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar;
            target=Path.GetFullPath(target);
            if(!target.StartsWith(root,StringComparison.OrdinalIgnoreCase)){Fail(new InvalidDataException("请选择 roms 下的机种子目录。"));return;}
            var relative=target.Substring(root.Length).Replace('\\','/');
            var dialog=new OpenFileDialog{Title="选择已有 ROM（仅复制，不替换、不解压、不转换）",Filter="ROM 文件|*.zip;*.nes;*.sfc;*.smc;*.gba;*.md;*.smd;*.bin;*.gen;*.pce;*.sgx;*.sms;*.gg;*.gb;*.dmg;*.gbc;*.cgb;*.32x;*.ngp;*.ngc;*.lnx;*.ws;*.wsc;*.vb;*.vboy;*.fds",Multiselect=true};
            if(dialog.ShowDialog(this)!=true)return;
            if(MessageBox.Show(this,"复制 "+dialog.FileNames.Length+" 个文件到:\n"+target+"\n不覆盖旧文件。请确认街机 ROM 版本与该核心匹配；完成后在 Wii 前端手动扫描。",
                "确认 ROM 导入",MessageBoxButton.OKCancel,MessageBoxImage.Question,MessageBoxResult.Cancel)!=MessageBoxResult.OK)return;
            SetBusy(true,"正在复制 ROM，请勿弹出存储设备…");
            int done=0;var errors=new List<string>();
            try
            {
                await Task.Run(()=>{foreach(string source in dialog.FileNames){try{library.ImportRom(source,relative);done++;}catch(Exception ex){errors.Add(Path.GetFileName(source)+": "+ex.Message);}}});
                await Scan(library);
                txtStatus.Text="ROM 已复制 "+done+" · 失败/跳过 "+errors.Count+"，请在 Wii 前端重新扫描。";
                if(errors.Count>0)MessageBox.Show(this,string.Join("\n",errors.Take(10)),"未导入项目（最多前10条）",MessageBoxButton.OK,MessageBoxImage.Warning);
            }
            finally{busy=false;Buttons();}
        }
        private void ShowConfig(object s,RoutedEventArgs e)
        {
            try
            {
                var text=new TextBox{Text=library.Configuration(),IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Margin=new Thickness(10)};
                var window=new Window{Title="Emulation Wii · 已安装核心与 emulators.cfg（只读）",Owner=this,Width=700,Height=540,
                    WindowStartupLocation=WindowStartupLocation.CenterOwner,Content=text,Background=Background};
                App.FitWindowOnOpen(window);window.ShowDialog();
            }
            catch(Exception ex){Fail(ex);}
        }
    }
}
