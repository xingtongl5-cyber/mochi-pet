# /// script
# dependencies = ["imageio-ffmpeg>=0.6,<0.7", "numpy"]
# ///
"""Build the bundled MCH2 from the specific eight 512x512 Muse takes."""
from pathlib import Path
import sys, struct, subprocess, tempfile, os
import numpy as np
from convert import ffmpeg, names, seconds

def transcode(path,count):
    # One pass on the green channel and its spill, keeping teal/blue material intact.
    raw=subprocess.check_output([ffmpeg,'-v','error','-nostdin','-i',str(path),'-an','-frames:v',str(count+1),'-vf','fps=24,scale=512:512','-pix_fmt','rgb24','-f','rawvideo','-'])
    frames=np.frombuffer(raw,np.uint8).reshape(count,512,512,3)
    premul=np.empty((count,512,512,4),np.uint8)
    for src,out in zip(frames,premul):
        r,g,b=src.astype(np.float32).transpose(2,0,1)
        excess=g-np.maximum(r,b)
        coverage=np.clip((214-excess)/171,0,1)
        out[:,:,0]=b*coverage
        out[:,:,1]=(g-np.maximum(excess-4,0))*coverage
        out[:,:,2]=r*coverage
        out[:,:,3]=coverage*255
    # Resample premultiplied video so transparent green pixels do not bleed into the contours.
    small=subprocess.check_output([ffmpeg,'-v','error','-f','rawvideo','-pix_fmt','bgra','-s','512x512','-r','24','-i','pipe:0','-vf','scale=160:160:flags=area','-pix_fmt','bgra','-f','rawvideo','-'],input=premul.tobytes())
    return np.frombuffer(small,np.uint8).reshape(count,160,160,4).copy()

def build(folder,dest):
    anchor=None
    with tempfile.NamedTemporaryFile(dir=dest.parent,delete=False) as f:
        tmp=Path(f.name)
    try:
        with tmp.open('wb') as out:
            out.write(struct.pack('<4sI',b'MCH2',8))
            for i,(name,sec) in enumerate(zip(names,seconds)):
                frames=transcode(folder/(name+'.mp4'),sec*24)
                if i==0:
                    # The supplied idle take has a single displaced still at each end.
                    frames[0]=frames[1];frames[-1]=frames[-2]
                    anchor=frames[1].astype('f')
                # Keep one translation per take. Never track moving ears or cancel a jump.
                def loss(offset):
                    return abs(np.roll(frames[0],offset,(0,1))-anchor).mean()
                offsets=[(y,x) for y in range(-1,2) for x in range(-3,4)]
                offset=min(offsets,key=loss)
                frames=np.roll(frames,offset,(1,2))
                for j,w in enumerate((1.,.62,.22)):
                    for k in (j,-1-j):
                        frames[k]=np.rint(anchor*w+frames[k]*(1-w))
                assert (frames[0]==frames[-1]).all()
                assert not frames[:,[0,-1],:,3].any() and not frames[:,:,[0,-1],3].any()
                a=frames[:,:,:,3:]
                frames[:,:,:,:3]=np.minimum(255,np.rint(frames[:,:,:,:3]*255.0/np.maximum(a,1)))
                frames[a[:,:,:,0]==0]=0
                out.write(struct.pack('<I4sII',i,b'MCHI',24,len(frames)))
                out.write(frames.tobytes())
                print(name,offset,len(frames))
        os.replace(tmp,dest)
    finally:tmp.unlink(missing_ok=True)
if __name__=='__main__':
    build(Path(sys.argv[1]),Path('dist/Mochi.mochipack'))
