"""Build self-contained Muse prompt sheets and the Windows release."""
from pathlib import Path
import html, zipfile
base=Path('dist/Muse')
rows=[
 ('01_idle',4,'待机','持续循环','双脚种在原位，肩膀随一次呼吸轻轻抬起再落下。中间自然眨眼一次，左耳尖轻弹，尾巴慢慢向外扫再收回，发梢有轻微跟随。整段安静，动作首尾速度连续。',1),
 ('02_wave',2,'挥手','启动、摸头、聊天回复、碎碎念','脸稍稍歪向一侧，笑着抬起画面右边的小手，掌心朝镜头，轻摆两次，放下手握回挎包带，另一只手始终握住背带。',2),
 ('03_think',3,'观察','AI 思考、看壁纸、执行任务','从小挎包抽出金边放大镜，凑到一只眼前好奇地看一眼，耳尖竖起，恍然大悟点头，放大镜放回挎包。动作从容。',3),
 ('04_mail',3,'收信','好友或房间消息','双手从挎包拿出一封粉色月牙蜡封信，抱在胸口，闭眼微笑一次，再睁眼把信轻轻放回包里。信封保持封口，表面没有文字。',5),
 ('05_jump',2,'欢呼','接星星、抓到鼠标、开心、跳舞','轻轻屈膝蓄力，双臂向上，开心地原地小跳一次，脚离地不超过画面高度的百分之六，双脚同时落地，膝盖缓冲，发梢和尾巴稍晚落下，站稳。',6),
 ('06_eat',3,'吃小鱼','投喂、好友送鱼','从小包中拿起金黄的鱼形点心，闭上眼开心咬一小口，脸颊鼓鼓地嚼两下，睁眼，将点心放回小包。点心是烤制糕点。',8),
 ('07_nap',4,'打盹','打个盹、深色壁纸互动','困倦地垂下耳尖，缓缓坐下抱着自己蓬松的尾巴闭眼打个盹，醒来睁眼，松开尾巴，轻快起身站好。全程保持地面高度不变。',7),
 ('08_run',2,'小跑','追鼠标时循环','正面朝镜头，原地小跑，左右脚交替迈步两轮，膝盖轻抬，双臂自然交替摆动，挎包和尾巴随动。身体不向前靠近，不向左右平移，最后一步回到同一落脚点，方便连续循环。',0)
]
def prompt(row):
    name,sec,title,event,move,art=row
    return f'制作一段{sec}秒、正方形、24 fps、无声的手绘 Q 版桌宠动画。上传的 START.png 同时作为第一帧和最后一帧。严格保持原图猫耳邮差的脸、眼睛、发型、帽子、衣服、挎包和尾巴。固定正面全身镜头，人物居中，脚底基线和人物比例锁定。背景全程纯亮绿 #00FF00，无渐变、投影、地面、粒子、文字、水印或其他角色。{move}最后回到参考图的站姿、表情与手位。四周留白，耳朵、靴子和尾巴不能出框。禁止镜头移动、缩放、切镜、额外肢体和整张图片上下平移。'
intro='每次只做一条。每条都上传 START.png，有尾帧选项时再选同一张。动作小图只用来说明中间姿势，别当作首帧。按文件名保存到同一个文件夹。优先正方形、24 fps、无声、绿幕 MP4。如果只能生成 5 秒，把提示词里的时长改成 5 秒，动作做慢一次，不要反复或留白。导入工具会调整到目标时长。'
guide='全部生成后，把 MP4 放进同一个文件夹 videos，按上面的英文文件名命名。只放视频，不要混入无关文件。也可以只生成部分动作，遗漏的由内置动画补齐。将 videos 和 convert.py 放在一起，在该目录使用 uv run convert.py videos --green 。首次使用 uv 需联网安装依赖。右键桌宠 → 偏好设置 → 导入动画，选择 videos/Mochi.mochipack。该文件约 54 MiB，导入后请保留。也可直接把视频压缩包发回对话。'
text=['团子  /  8 条动作，共 23 秒',intro]
cards=[]
for i,r in enumerate(rows):
    name,sec,title,event,move,art=r
    headline=f'{name}.mp4  ·  {title}  /  {sec} 秒'
    text.extend([headline+'  ·  '+event,prompt(r)])
    src=f'pose-{art}.png' if art else 'START.png'
    cards.append(f'<article><img alt="姿势示意" src="{src}"><div><b>{name}.mp4</b><h2>{title} · {sec} 秒</h2><small>{event}</small><p>{html.escape(prompt(r))}</p><button onclick="copyPrompt(this)">复制这条提示词</button></div></article>')
(base/'提示词.txt').write_text('\n\n'.join(text+[guide]),encoding='utf-8-sig')
page='''<!doctype html><html lang="zh"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>团子 · Muse 动作清单</title>
<style>
*{box-sizing:border-box}body{background:#f9f5eb;color:#204b48;margin:30px auto;max-width:850px;padding:12px;font:16px/1.75 "Microsoft YaHei",sans-serif}
header,article,footer{padding:24px;margin-bottom:16px;border-radius:20px;background:white}header{background:#ffead7}article,header{display:flex;gap:24px;align-items:flex-start}h1,h2,p{margin:0 0 8px}b,small{color:#9a4d31}p{font-size:15px}button{border:0;border-radius:12px;padding:12px 18px;background:#216760;color:white;cursor:pointer}img{width:130px;border-radius:16px}header img{width:170px}small{display:block;margin-bottom:10px}@media(max-width:600px){article,header{display:block}img{width:90px}}@media print{article{break-inside:avoid}button{display:none}}
</style><header><img src="START.png"><div><b>团子小屋  /  MUSE</b><h1>8 条动作，共 23 秒</h1><p>'''+intro+'''</p></div></header>'''+''.join(cards)+'''<footer><h2>整包导入</h2>'''+guide+'''</footer>
<script>async function copyPrompt(b){const p=b.parentNode.querySelector('p');try{await navigator.clipboard.writeText(p.innerText);b.innerText='已复制'}catch{const s=window.getSelection();s.selectAllChildren(p);b.innerText='已选中，请按 Ctrl+C'}}</script></html>'''
(base/'打开我.html').write_text(page,encoding='utf8')
def archive(name,files):
    with zipfile.ZipFile('dist/'+name,'w',zipfile.ZIP_DEFLATED) as z:
        for f in files:z.write(f,Path(f).name)
    with zipfile.ZipFile('dist/'+name) as z:assert z.testzip() is None
archive('Mochi-Muse.zip',[base/f for f in ['START.png','打开我.html','提示词.txt']]+[base/f'pose-{i}.png' for i in (1,2,3,5,6,7,8)]+['convert.py','dist/Mochi.exe'])
release=['dist/Mochi.exe','docs/WINDOWS.md','relay.mjs','convert.py','dist/mochi-idle.png']
if Path('dist/Mochi.mochipack').is_file():
    release.insert(1,'dist/Mochi.mochipack')
archive('Mochi-Windows.zip',release)
