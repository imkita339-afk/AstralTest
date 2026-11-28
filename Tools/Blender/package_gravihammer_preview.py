"""Compose Blender's actual renders and encode its loop; no generated imagery."""
import sys, tempfile, subprocess, json
from pathlib import Path

deps=Path(tempfile.gettempdir())/'astral-gravihammer-tools'
sys.path.insert(0,str(deps))
from PIL import Image, ImageDraw, ImageFont
import imageio_ffmpeg

ROOT=Path(__file__).resolve().parents[2]
OUT=ROOT/'Docs/Previews/Gravihammer'
canvas=Image.new('RGB',(2400,1700),(12,14,23))
draw=ImageDraw.Draw(canvas)
title=ImageFont.truetype('C:/Windows/Fonts/georgia.ttf',67)
body=ImageFont.truetype('C:/Windows/Fonts/segoeui.ttf',25)
small=ImageFont.truetype('C:/Windows/Fonts/segoeui.ttf',21)
draw.text((62,38),'Гравимолот',font=title,fill=(232,219,201))
draw.text((65,122),'Модель по концепту · Blender · Анимированное звёздное ядро',font=body,fill=(151,149,170))
draw.line((64,171,2335,171),fill=(77,59,43),width=2)

def panel(file,rect,label):
    image=Image.open(OUT/file).convert('RGB')
    image.thumbnail((rect[2],rect[3]),Image.Resampling.LANCZOS)
    x=rect[0]+(rect[2]-image.width)//2;y=rect[1]+(rect[3]-image.height)//2
    canvas.paste(image,(x,y))
    draw.text((rect[0]+10,rect[1]+rect[3]+8),label,font=small,fill=(179,168,153))

panel('Hero.png',(15,190,1270,1355),'01 / Общий вид')
panel('Front.png',(1330,195,490,665),'02 / Спереди')
panel('Side.png',(1840,195,490,665),'03 / Сбоку')
panel('Core.png',(1320,933,1020,700),'04 / Парящее ядро и открытая оправа')
draw.text((65,1640),'Камень · бронза · кожаная обмотка · янтарные разломы · гравитационная орбита',font=small,fill=(130,130,146))
canvas.save(OUT/'Gravihammer-Sheet.png')

frames=Path(tempfile.gettempdir())/'AstralGravihammerFrames'
files=sorted(frames.glob('*.png'))
if len(files)==60:
    ffmpeg=imageio_ffmpeg.get_ffmpeg_exe()
    subprocess.run([ffmpeg,'-y','-framerate','15','-i',str(frames/'%03d.png'),'-c:v','libx264',
                    '-pix_fmt','yuv420p','-crf','18','-movflags','+faststart',str(OUT/'Gravihammer-FX.mp4')],check=True,capture_output=True)
    pictures=[]
    for file in files:
        image=Image.open(file).convert('RGB')
        image.thumbnail((648,446),Image.Resampling.LANCZOS)
        pictures.append(image)
    pictures[0].save(OUT/'Gravihammer-FX.webp',save_all=True,append_images=pictures[1:],
                     duration=[70,60,70]*20,loop=0,quality=86,method=4)
    palette=pictures[0].quantize(colors=256)
    frames8=[image.quantize(palette=palette,dither=Image.Dither.FLOYDSTEINBERG) for image in pictures]
    frames8[0].save(OUT/'Gravihammer-FX.gif',save_all=True,append_images=frames8[1:],
                    duration=[70,60,70]*20,loop=0,optimize=False,disposal=2)
    print('PREVIEW PACKAGED',json.dumps({'animation_frames':len(files),'seconds':4,'gif':str(OUT/'Gravihammer-FX.gif')}))
else:
    print('SHEET READY; animation frames not yet complete:',len(files))
