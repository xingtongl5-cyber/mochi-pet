set -eu
mkdir -p dist
cd win
f=C:/Windows/Microsoft.NET/Framework64/v4.0.30319
compile_mochi() {
 "$f/csc.exe" -nologo -codepage:65001 -optimize+ -r:"$f/WPF/PresentationFramework.dll" -r:"$f/WPF/PresentationCore.dll" -r:"$f/WPF/WindowsBase.dll" -r:"$f/WPF/UIAutomationClient.dll" -r:"$f/WPF/UIAutomationTypes.dll" -r:"$f/WPF/System.Speech.dll" -r:System.Net.Http.dll -r:System.Numerics.dll -r:System.Xaml.dll -r:System.Web.Extensions.dll -r:System.Drawing.dll -r:System.Security.dll -r:System.Windows.Forms.dll -r:"$f/System.IO.Compression.dll" -r:"$f/System.IO.Compression.FileSystem.dll" "$@"
}
compile_mochi -out:../dist/Pack.exe Pack.cs
../dist/Pack.exe
m=C:/Windows/System32/WinMetadata
build_pet() {
 compile_mochi -win32manifest:Mochi.manifest "$@" -r:"$f/System.Runtime.WindowsRuntime.dll" -r:"$f/System.Runtime.dll" -r:"$f/System.Numerics.Vectors.dll" -r:"$m/Windows.UI.winmd" -r:"$m/Windows.Foundation.winmd" -r:"$m/Windows.Graphics.winmd" -r:"$m/Windows.System.winmd" Backdrop.cs Room.cs Services.cs Update.cs Models.cs AudioMeter.cs Bond.cs Characters.cs Interact.cs Play.cs DesktopControl.cs DesktopAgent.cs Pet.cs Friends.cs Pairing.cs Actions.cs Voice.cs Sprite.cs Motion.cs Clips.cs Mail.cs Routines.cs Companion.cs Gallery.cs Glass.cs Panel.cs Ui.cs -resource:Sequoia.xaml,Sequoia.xaml -resource:../dist/atlas.bin,atlas.bin
}
build_pet -target:winexe -out:../dist/Mochi.exe
if [[ "${1:-}" == test ]]; then
 build_pet -main:Test -out:../dist/Test.exe Test.cs
 build_pet -main:Playback -out:../dist/Playback.exe Playback.cs
fi
