"""Compose truthful concept / rejected v1 / rendered v2 comparisons and phase clips."""
from pathlib import Path
import json,sys
from PIL import Image,ImageDraw,ImageFont
ROOT=Path(__file__).resolve().parents[2]
PRE=ROOT/'Docs/Previews/CemeteryEnemies/Rework-v2'
STATIC_ONLY='--static-only' in sys.argv
OLD=ROOT/'Docs/Previews/CemeteryEnemies'
REF=ROOT/'Docs/Concepts/Enemies/Turnarounds'
font=lambda size:ImageFont.truetype('C:/Windows/Fonts/segoeui.ttf',size)
title=font(48);body=font(24);small=font(20)
ids=[('flying-star','Летающая звезда','01-flying-star.png'),('energy-cube','Куб энергии','02-energy-cube.png'),('star-slime','Звёздная слизь','03-star-slime.png')]
def panel(canvas,im,rect):
    im=im.convert('RGB');im.thumbnail((rect[2],rect[3]),Image.Resampling.LANCZOS)
    canvas.paste(im,(rect[0]+(rect[2]-im.width)//2,rect[1]+(rect[3]-im.height)//2))
def concept_front(path):
    im=Image.open(path);w,h=im.size
    return im.crop((int(w*.015),int(h*.035),int(w*.325),int(h*.423)))
compare=Image.new('RGB',(2560,2060),(19,22,29));draw=ImageDraw.Draw(compare)
draw.text((40,25),'КЛАДБИЩЕ ЗВЁЗД · ПЕРЕДЕЛКА v2',font=title,fill=(236,228,240))
draw.text((42,90),'Концепт → отвергнутая версия → новая геометрия и материалы',font=body,fill=(181,172,197))
headers=['Исходный концепт','v1 · отвергнута','v2 · спереди','v2 · 3/4','v2 · нейтральная глина']
for col,text in enumerate(headers):draw.text((44+col*505,151),text,font=body,fill=(221,209,230))
for row,(id,label,ref) in enumerate(ids):
    y=203+row*605
    images=[concept_front(REF/ref),Image.open(OLD/(id+'-three-quarter.png')),Image.open(PRE/(id+'-front.png')),Image.open(PRE/(id+'-three-quarter.png')),Image.open(PRE/(id+'-clay.png'))]
    for col,im in enumerate(images):panel(compare,im,(35+col*505,y,490,525))
    draw.text((42,y+543),label,font=body,fill=(222,211,232))
draw.text((42,2022),'v2 — настоящие Blender-рендеры экспортированных игровых мешей; это не кадры новой Unity-сборки.',font=small,fill=(154,157,173))
compare.save(PRE/'Concept-v1-v2-Comparison.png')
sheet=Image.new('RGB',(2400,2040),(19,22,29));draw=ImageDraw.Draw(sheet)
draw.text((45,25),'НОВЫЕ ИГРОВЫЕ МЕШИ · v2',font=title,fill=(236,228,240))
draw.text((45,91),'Обычный свет · без bloom · пять лучей / восемь угловых масс / семь лопастей',font=body,fill=(181,172,197))
columns=[('front','Спереди'),('side','Сбоку'),('three-quarter','3/4'),('game-camera','Игровая камера · 65° / 22°')]
for col,(_,label) in enumerate(columns):draw.text((50+col*590,151),label,font=body,fill=(218,209,230))
for row,(id,label,_) in enumerate(ids):
    y=207+row*600
    for col,(suffix,_) in enumerate(columns):panel(sheet,Image.open(PRE/(id+'-'+suffix+'.png')),(40+col*590,y,575,525))
    draw.text((45,y+540),label,font=body,fill=(221,210,234))
draw.text((45,2005),'Кадры с параметрами игровой камеры выполнены в Blender. Реальную новую Unity-съёмку делает интегратор.',font=small,fill=(154,157,173))
sheet.save(PRE/'CemeteryEnemies-v2-Sheet.png')
clips={}
for id,_,_ in ([] if STATIC_ONLY else ids):
    files=sorted((PRE/(id+'-frames')).glob('*.png'));assert len(files)==36
    source=ROOT/'Docs/Models/CemeteryEnemies/Rework-v2/CemeteryEnemies-v2.blend'
    assert all(p.stat().st_mtime>=source.stat().st_mtime for p in files),'Refuse to package stale intermediate phase frames'
    frames=[Image.open(p).convert('RGB') for p in files]
    frames[0].save(PRE/(id+'-phases.webp'),save_all=True,append_images=frames[1:],duration=83,loop=0,quality=87)
    frames[0].save(PRE/(id+'-phases.gif'),save_all=True,append_images=frames[1:],duration=83,loop=0,optimize=False)
    clips[id]={'frames':36,'fps':12,'duration':3,'source':'actual v2 game meshes; independent phase-pose preview'}
if not STATIC_ONLY:(PRE/'preview-package.json').write_text(json.dumps(clips,indent=2),encoding='utf8')
print('CEMETERY v2 COMPARISONS AND PHASES PACKAGED')
