"""Package rendered evidence. Old Unity and new Blender are labelled as different sources."""
from pathlib import Path
from PIL import Image,ImageDraw,ImageFont
import json

ROOT=Path(__file__).resolve().parents[2]
OUT=ROOT/'Docs/Reports/2026-11-24/VfxRework/Preview'
frames=sorted((OUT/'Mars-frames').glob('frame-*.png'))
assert len(frames)==30, f'Need all 30 final frames, found {len(frames)}'
font=lambda size:ImageFont.truetype('C:/Windows/Fonts/segoeui.ttf',size)
label=font(22);small=font(17)
animation=[]
for i,p in enumerate(frames):
    source=Image.open(p).convert('RGB').resize((640,480),Image.Resampling.LANCZOS)
    frame=Image.new('RGB',(640,534),(12,16,25));frame.paste(source,(0,54));d=ImageDraw.Draw(frame)
    seconds=i/12
    phase='Подготовка' if seconds<1 else 'Выброс и контакт' if seconds<1.35 else 'Удержание' if seconds<1.74 else 'Уход' if seconds<2.2 else 'Завершение'
    d.text((16,5),phase,font=label,fill=(235,231,243));d.text((16,32),'Blender · игровые меши · не захват Unity',font=small,fill=(162,176,199));animation.append(frame)
durations=[90 if i%3==2 else 80 for i in range(30)]
animation[0].save(OUT/'Mars-phases.webp',save_all=True,append_images=animation[1:],duration=durations,loop=0,quality=85)
animation[0].save(OUT/'Mars-phases.gif',save_all=True,append_images=animation[1:],duration=durations,loop=0,optimize=False)

sheet=Image.new('RGB',(1500,1170),(10,14,23));draw=ImageDraw.Draw(sheet)
draw.text((34,20),'VFX · переделка формы и материала',font=font(34),fill=(235,231,243))
draw.text((35,70),'Разные источники и камеры: сравнение конструкции, не игровой A/B.',font=font(21),fill=(166,180,201))
draw.text((35,115),'Было · отвергнутая версия · Unity',font=font(23),fill=(224,191,180))
draw.text((780,115),'Новая версия · те же меши · Blender',font=font(23),fill=(186,212,203))
old=Image.open(ROOT/'Logs/CombatReworkReview/Integrated3/vfx/Mars-erupt-full.png').convert('RGB').crop((490,260,990,660));old.thumbnail((700,485),Image.Resampling.LANCZOS)
new=Image.open(OUT/'Mars-action.png').convert('RGB');new.thumbnail((700,485),Image.Resampling.LANCZOS)
sheet.paste(old,(35+(700-old.width)//2,160));sheet.paste(new,(780+(700-new.width)//2,160))
draw.text((35,665),'Гранёный минерал, светлые скосы, обоймы и двусторонняя горячая вставка',font=font(23),fill=(220,223,234))
for col,(index,title) in enumerate([(10,'Подготовка'),(14,'Выброс'),(22,'Восстановление'),(26,'Уход')]):
    im=Image.open(frames[index]).convert('RGB').resize((350,263),Image.Resampling.LANCZOS)
    x=35+col*366;sheet.paste(im,(x,718));draw.text((x,995),title,font=label,fill=(225,226,237))
draw.text((35,1057),'Ни bloom, ни игровая постобработка в этом нейтральном исследовании не используются.',font=font(21),fill=(162,177,199))
draw.text((35,1092),'Реальная оценка GPU/газа/читаемости — новая общая сборка и PNG-последовательности интегратора.',font=font(21),fill=(162,177,199))
sheet.save(OUT/'Mars-before-after-and-phases.png')
(OUT/'animation-provenance.json').write_text(json.dumps(dict(source='30 Blender frames reading the runtime Shapes.json',frames=30,fps=12,seconds=2.5,unityCapture=False,script='Tools/VfxRework/Preview-VfxMatter.py --mars-only'),indent=2),encoding='utf-8')
print('PACKAGED: Mars-phases.gif/webp and labelled before/after phase sheet')
