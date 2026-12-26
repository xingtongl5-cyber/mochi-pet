# /// script
# dependencies = ["imageio-ffmpeg>=0.6,<0.7"]
# ///
"""Create a silent 24 fps preview from the actual WPF export."""
from pathlib import Path
from convert import ffmpeg
import subprocess
raw=Path('dist/muse.bgra')
assert raw.stat().st_size==552*180*180*4
def render(*args):
    subprocess.run([ffmpeg,'-loglevel','error','-y','-f','rawvideo','-pix_fmt','bgra','-s','180x180','-r','24','-i',str(raw),*args],check=True)
scene='color=c=0xE6F3EE:s=216x216:r=24,format=bgra[bg];[bg][0:v]overlay=x=18:y=18:alpha=premultiplied:format=rgb:shortest=1,scale=432:432:flags=lanczos,format=yuv420p'
render('-filter_complex',scene,'-frames:v','552','-an','-c:v','libx264','-pix_fmt','yuv420p','-crf','14','-movflags','+faststart','dist/Mochi-preview.mp4')
render('-filter_complex',scene+",select='eq(n,61)+eq(n,118)+eq(n,187)+eq(n,257)+eq(n,312)+eq(n,369)+eq(n,451)+eq(n,531)',scale=216:216,tile=4x2",'-frames:v','1','dist/Mochi-actions.png')
