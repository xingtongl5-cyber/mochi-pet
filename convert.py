# /// script
# dependencies = ["imageio-ffmpeg>=0.6,<0.7"]
# ///
"""Convert one idle clip or one directory of numbered Muse videos."""
import argparse, pathlib, subprocess, struct, tempfile, os
import imageio_ffmpeg
ffmpeg=imageio_ffmpeg.get_ffmpeg_exe()
names=['01_idle','02_wave','03_think','04_mail','05_jump','06_eat','07_nap','08_run']
seconds=[4,2,3,3,2,3,4,2]

def encode(source,green,rate,target=None):
    filters=[]
    opts=['-c:v','libvpx-vp9'] if source.suffix.lower()=='.webm' else []
    if target:
        # Uniform time remapping preserves the last frame of fixed-length exports.
        import re
        meta=subprocess.run([ffmpeg,'-nostdin','-i',str(source)],capture_output=True).stderr
        match=re.search(rb'Duration: (\d+):(\d+):([\d.]+)',meta)
        if not match: raise ValueError('Missing duration: '+str(source))
        h,m,s=map(float,match.groups())
        length=3600*h+60*m+s
        if not 0.5<=length<=15: raise ValueError('Expected 0.5-15 seconds: '+str(source))
        filters+=['setpts=(PTS-STARTPTS)*%.9f'%(target/length)]
    filters+=['fps='+str(rate)]
    if green:
        filters+=['format=rgba','colorkey=0x00ff00:0.24:0.09','despill=type=green']
    filters+=['scale=160:160:force_original_aspect_ratio=decrease:flags=lanczos','format=bgra','pad=160:160:(ow-iw)/2:(oh-ih)/2:color=black@0']
    limit=target*rate if target else 180
    data=subprocess.check_output([ffmpeg,'-loglevel','error','-nostdin',*opts,'-i',str(source),'-frames:v',str(limit),'-an','-vf',','.join(filters),'-pix_fmt','bgra','-f','rawvideo','-'])
    size=160*160*4
    n=len(data)//size
    if len(data)%size or n<2: raise ValueError('Invalid clip: '+str(source))
    if target and n<limit:
        if limit-n>3: raise ValueError('Short decode: '+str(source))
        data+=data[-size:]*(limit-n)
        n=limit
    print(source.name,n,'frames')
    return struct.pack('<4sII',b'MCHI',rate,n)+data

def convert(source,green=False,rate=24):
    dst=source.with_suffix('.mochi')
    if source.resolve()==dst.resolve():raise ValueError('Input must be a video')
    dst.write_bytes(encode(source,green,rate))
    return dst

def batch(folder,green=True,rate=24):
    sources={}
    for f in sorted(folder.iterdir()):
        if not f.is_file() or f.suffix.lower() not in ('.mp4','.mov','.webm'):continue
        stem=f.stem.lower()
        if stem not in names:raise ValueError('Check file name: '+f.name)
        if stem in sources:raise ValueError('Duplicate: '+stem)
        sources[stem]=f
    if not sources:raise ValueError('No numbered videos')
    dst=folder/'Mochi.mochipack'
    with tempfile.NamedTemporaryFile(dir=folder,delete=False) as out:
        tmp=pathlib.Path(out.name)
    try:
        with tmp.open('wb') as out:
            out.write(struct.pack('<4sI',b'MCH2',len(sources)))
            for i,stem in enumerate(names):
                if stem not in sources:
                    print('Built-in fallback:',stem)
                    continue
                out.write(struct.pack('<I',i))
                out.write(encode(sources[stem],green,rate,seconds[i]))
        os.replace(tmp,dst)
    finally:tmp.unlink(missing_ok=True)
    print(dst)
    return dst

if __name__=='__main__':
    parser=argparse.ArgumentParser()
    parser.add_argument('source',type=pathlib.Path)
    parser.add_argument('--green',action='store_true')
    parser.add_argument('--fps',type=int,default=24,choices=range(8,31))
    args=parser.parse_args()
    (batch if args.source.is_dir() else convert)(args.source,args.green,args.fps)
