# /// script
# dependencies = ["imageio-ffmpeg>=0.6,<0.7"]
# ///
import tempfile, pathlib, subprocess, struct, shutil
from convert import batch, names, seconds, ffmpeg
with tempfile.TemporaryDirectory() as path:
    root=pathlib.Path(path)
    first=root/'01_idle.mp4'
    subprocess.run([ffmpeg,'-loglevel','error','-f','lavfi','-i','color=c=0x00FF00:s=320x320:r=24:d=5','-vf','drawbox=x=130:y=130:w=60:h=60:color=red:t=fill',str(first)],check=True)
    for name in names[1:]:shutil.copyfile(first,root/(name+'.mp4'))
    pack=batch(root)
    with pack.open('rb') as f:
        assert f.read(8)==b'MCH2\x08\0\0\0'
        for i,sec in enumerate(seconds):
            assert struct.unpack('<I4sII',f.read(16))==(i,b'MCHI',24,24*sec)
            data=f.read(102400)
            assert data[3]<5 and data[4*(80*160+80)+3]>250
            f.seek((24*sec-1)*102400,1)
        assert not f.read()
    print('PASS 552 frames, 8 slots, foreground and alpha')
    subprocess.run(['dist/Playback.exe',str(pack)],check=True,timeout=25)
