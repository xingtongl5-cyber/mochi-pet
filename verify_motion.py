# /// script
# dependencies = ["imageio-ffmpeg>=0.6,<0.7"]
# ///
from convert import ffmpeg,convert
import subprocess,pathlib
def run(*args):subprocess.run([ffmpeg,'-loglevel','error','-y',*args],check=True)
subprocess.run(['dist/Playback.exe'],check=True,timeout=19)
src=['-f','rawvideo','-pix_fmt','bgra','-s','180x176','-r','25','-i','dist/run.raw']
run(*src,'-vf','scale=360:352:flags=lanczos,format=yuv420p','-c:v','libx264','-crf','14','-movflags','+faststart','dist/playback.mp4')
run(*src,'-vf','select=not(mod(n\\,14)),tile=5x4','-frames:v','1','dist/contact.png')
run(*src,'-vf','unpremultiply=inplace=1,format=yuva420p','-t','3','-c:v','libvpx-vp9','-auto-alt-ref','0','dist/example.webm')
convert(pathlib.Path('dist/example.webm'))
