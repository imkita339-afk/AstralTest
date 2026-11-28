"""Compose labelled exact-field inspection renders. Does not touch game assets."""
from pathlib import Path
from PIL import Image,ImageDraw,ImageFont

ROOT=Path(__file__).resolve().parents[2]
OUTPUT=ROOT/'Docs/Previews/CemeteryEnemies/Polish-2026-11-26'
font=ImageFont.truetype('C:/Windows/Fonts/segoeui.ttf',24)
small=ImageFont.truetype('C:/Windows/Fonts/segoeui.ttf',19)
names=['slime-actual-field-three-quarter','slime-actual-field-t024','slime-actual-field-t056','slime-actual-field-t088']
labels=['Frame 000 / idle-moving blend','Frame 024 / windup pressure','Frame 056 / travelling mass','Frame 088 / recovery']
sheet=Image.new('RGB',(1600,1230),(22,24,31));draw=ImageDraw.Draw(sheet)
draw.text((30,18),'Exact runtime isosurface / independent geometry preview',font=font,fill='white')
draw.text((30,55),'C# field and welded mesh; Blender material. Unity shader / gameplay review pending.',font=small,fill=(180,186,204))
frames=[]
for k,(name,label) in enumerate(zip(names,labels)):
    source=Image.open(OUTPUT/(name+'.png')).convert('RGB');source.thumbnail((780,530))
    x=20+(k%2)*800;y=108+(k//2)*550;sheet.paste(source,(x,y))
    draw.text((x+12,y+505),label,font=small,fill='white')
    frame=Image.new('RGB',(780,600),(22,24,31));source=Image.open(OUTPUT/(name+'.png')).convert('RGB');source.thumbnail((780,546))
    frame.paste(source,(0,0));d=ImageDraw.Draw(frame);d.text((12,552),'Discrete C# field snapshots / Blender / not Unity',font=small,fill='white');frames.append(frame)
sheet.save(OUTPUT/'Slime-runtime-field-sheet.png')
frames=frames+frames[-2:0:-1]
frames[0].save(OUTPUT/'Slime-runtime-field-motion.gif',save_all=True,append_images=frames[1:],duration=320,loop=0,optimize=True)
print('Composed labelled form sheet and discrete snapshot GIF. Game resources untouched.')
