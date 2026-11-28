"""Arrange the real Blender renders; encode actual rendered phase frames."""
from pathlib import Path
from PIL import Image,ImageDraw,ImageFont
ROOT=Path(__file__).resolve().parents[2]
PRE=ROOT/'Docs/Previews/CemeteryEnemies'
font=lambda size:ImageFont.truetype('C:/Windows/Fonts/segoeui.ttf',size)
title=font(52);body=font(25);small=font(21)
sheet=Image.new('RGB',(2400,2050),(20,23,31));draw=ImageDraw.Draw(sheet)
draw.text((50,30),'КЛАДБИЩЕ ЗВЁЗД · 3D',font=title,fill=(234,227,241))
draw.text((52,102),'Игровые меши · обычный свет · без bloom · Blender, не захват Unity',font=body,fill=(168,169,186))
columns=[('front','Спереди'),('side','Сбоку'),('three-quarter','3/4'),('game-camera','Игровая камера · 65° / 22°')]
for col,(_,label) in enumerate(columns):draw.text((60+col*590,162),label,font=body,fill=(204,193,217))
for row,(id,label) in enumerate([('flying-star','01  Летающая звезда'),('energy-cube','02  Куб энергии'),('star-slime','03  Звёздная слизь')]):
    y=218+row*600
    for col,(suffix,_) in enumerate(columns):
        im=Image.open(PRE/(id+'-'+suffix+'.png')).convert('RGB');im.thumbnail((570,525),Image.Resampling.LANCZOS)
        x=50+col*590+(570-im.width)//2;yy=y+(525-im.height)//2;sheet.paste(im,(x,yy))
    draw.text((54,y+535),label,font=body,fill=(214,204,225))
draw.text((54,2020),'Форма без эмиссии, полный игровой ракурс и отдельные анимации сохранены рядом.',font=small,fill=(150,153,170))
sheet.save(PRE/'CemeteryEnemies-Sheet.png')
for id in ('flying-star','energy-cube','star-slime'):
    files=sorted((PRE/(id+'-frames')).glob('*.png'));assert len(files)==36
    frames=[Image.open(p).convert('RGB') for p in files]
    frames[0].save(PRE/(id+'-phases.webp'),save_all=True,append_images=frames[1:],duration=83,loop=0,quality=86)
    frames[0].save(PRE/(id+'-phases.gif'),save_all=True,append_images=frames[1:],duration=83,loop=0,optimize=False)
print('CEMETERY PREVIEWS PACKAGED')
