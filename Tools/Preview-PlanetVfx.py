"""Offline geometry contact sheet. Uses shipped textures, never edits game art.
This is explicitly not a Unity screenshot; run PlanetVfxVerification for GPU captures.
"""
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont
import math

ROOT = Path(__file__).resolve().parent.parent
OUT = ROOT / "Docs/Reports/2026-11-24/VfxPreview"
OUT.mkdir(exist_ok=True)
S = 2
canvas = Image.new("RGB", (1440*S, 1260*S), "#080b14")
d = ImageDraw.Draw(canvas)
FONT = Path("C:/Windows/Fonts/segoeui.ttf")
def font(size): return ImageFont.truetype(str(FONT), size*S)
def text(x,y,value,size=17,color="#b6c0d2"): d.text((x*S,y*S), value, font=font(size), fill=color)
def line(points,color,width=1): d.line([(x*S,y*S) for x,y in points],fill=color,width=max(1,round(width*S)),joint="curve")
def arc(cx,cy,rx,ry,start,sweep,color,width=1):
    n=max(8,round(abs(sweep)/5))
    line([(cx+math.cos(math.radians(start+sweep*i/n))*rx,cy+math.sin(math.radians(start+sweep*i/n))*ry) for i in range(n+1)],color,width)
def dot(x,y,r,color): d.ellipse(((x-r)*S,(y-r)*S,(x+r)*S,(y+r)*S),fill=color)

names=["Меркурий","Венера","Земля","Луна","Марс","Фобос","Нептун","Плутон","Spatium"]
colors=["#aabccf","#d69b5b","#68c9a5","#a4b8e2","#da6542","#ba768c","#549bd8","#9776bf","#76cddf"]
atlas=Image.open(ROOT/"Assets/Astral/Resources/Progression/PlanetAtlas.png").convert("RGBA")
spatium=Image.open(ROOT/"Assets/Astral/Resources/Progression/Spatium.png").convert("RGBA")
w,h=atlas.width//4,atlas.height//2
text(42,24,"Планеты · новый язык эффектов",31,"#e8edf7")
text(42,70,"Геометрический предпросмотр нового кода и исходных текстур. Это не захват из Unity.",17)
text(42,102,"Круглая альфа · короткий контакт · прозрачные области · общий цвет в поле и в мире",16,"#899ab3")
for i,name in enumerate(names):
    x=83+i*159;y=207
    img=spatium if i==8 else atlas.crop(((i%4)*w,(i//4)*h,(i%4+1)*w,(i//4+1)*h))
    img=img.resize((116*S,116*S),Image.Resampling.LANCZOS)
    canvas.paste(img,((x-58)*S,(y-58)*S),img)
    c=colors[i];r=48
    if i==0:
        arc(x,y,r,r,-35,75,c);arc(x,y,r,r,145,75,c)
    elif i==1:
        arc(x,y,r,r,20,140,c);arc(x,y,r,r,200,140,c)
        for j in range(3):
            a=j*math.tau/3;line([(x+math.cos(a)*r,y+math.sin(a)*r),(x+math.cos(a)*(r-4),y+math.sin(a)*(r-4))],c)
    elif i==2:
        arc(x,y,r,r,0,340,c)
        for j in (0,1):dot(x+(-1 if j else 1)*r,y,2,c)
    elif i==3:arc(x,y,r,r,65,220,c);arc(x,y,r-2,r-2,85,180,c)
    elif i==4:
        arc(x,y,r,r,15,150,c)
        for j in range(3):
            a=math.radians(-120+j*30);line([(x+math.cos(a)*(r-2),y+math.sin(a)*(r-2)),(x+math.cos(a)*(r+3),y+math.sin(a)*(r+3))],c,1.2)
    elif i==5:
        arc(x,y,r,r,15,150,c)
        for sign in (-1,1):line([(x+sign*r*.7,y-r*.7),(x+sign*r*.85,y-r*1.05)],c,1.2)
    elif i==6:
        for j in range(3):arc(x,y,r-j*2,r-j*2,25+j*8,90,c)
    elif i==7:
        for j in range(3):arc(x,y,r,r,j*120,60,c)
    else:
        for j in range(4):arc(x,y,r,r,j*90+30,30,c)
    text(x-50,274,name,17,"#dce4f2")
line([(42,313),(1395,313)],"#243042")

def panel(col,row,title,note,color):
    x=42+col*470;y=341+row*284
    text(x,y,title,22,"#e4eaf5");text(x,y+34,note,15,"#91a1b9")
    return x+206,y+159,color

# Geometry mirrors the code, with a fixed oblique projection on a flat review floor.
cx,cy,c=panel(0,0,"Марс / подготовка","Постоянная область + заполняющийся контур",colors[4])
arc(cx,cy,113,47,0,360,"#9c4c37",1.4);arc(cx,cy,99,41,-90,234,c,2)
roots=[]
for i in range(7):
    a=i*2.399963;r=0 if i==0 else 84*math.sqrt(i/6)
    x=cx+math.cos(a)*r;y=cy+math.sin(a)*r*.42;roots.append((x,y))
    line([(x-5,y),(x,y-2),(x+5,y),(x,y+5)],c)
cx,cy,c=panel(1,0,"Марс / выброс","Резкий выход · серебристая грань · уход",colors[4])
arc(cx,cy,113,47,0,360,"#824331",1)
for i in sorted(range(7),key=lambda i: roots[i][1]):
    a=i*2.399963;r=0 if i==0 else 84*math.sqrt(i/6);x=cx+math.cos(a)*r;y=cy+math.sin(a)*r*.42
    line([(x,y),(x,y-71)],c,3);line([(x-5,y-63),(x,y-86),(x+5,y-63),(x-5,y-63)],c,1.4);line([(x+1,y-9),(x+1,y-79)],"#ffd7b4",1)
cx,cy,c=panel(2,0,"Земля / самонаведение","Спиральный след + подтверждённый контакт",colors[2])
for i in range(6):
    points=[]
    for j in range(33):
        s=j/32;a=s*4+i*math.tau/6
        points.append((cx+65-s*155,cy-17+math.sin(a)*(5+s*6)))
    line(points,c,1)
line([(cx+63,cy-25),(cx+77,cy-17),(cx+63,cy-9)],"#b1f1d5",2)
arc(cx+119,cy-17,17,17,0,306,c)
for i in range(5):
    a=i*2.399963;line([(cx+119+math.cos(a)*13,cy-17+math.sin(a)*13),(cx+119+math.cos(a)*24,cy-17+math.sin(a)*24)],c)

cx,cy,c=panel(0,1,"Луна / замедление","Точная граница · сходящиеся серпы",colors[3])
arc(cx,cy,142,59,0,360,"#737f9e");arc(cx,cy,111,46,35,250,c)
for i in range(6):arc(cx,cy,71,30,i*60+3,32,c,1.5)
cx,cy,c=panel(1,1,"Венера / тяжёлая аура","Тонкая граница · движение внутрь",colors[1])
arc(cx,cy,115,49,0,360,"#86653f");arc(cx,cy,72,30,35,280,c,1.6)
for sign in (-1,1):
    line([(cx+sign*106,cy-4),(cx+sign*81,cy-4),(cx+sign*87,cy-10)],c)
cx,cy,c=panel(2,1,"Нептун / волна","Сбор на 13–14-м попадании, волна на 15-м",colors[6])
arc(cx,cy,115,49,0,360,c,2.4);arc(cx,cy,92,39,0,360,"#486f9c",1.1)
for i in range(6):
    r=115*(.55+i*.045);arc(cx,cy,r,r*.42,i*60,36,c)

cx,cy,c=panel(0,2,"Меркурий / инерция","Парные серебристые следы при ускорении",colors[0])
for sign in (-1,1):
    line([(cx+sign*(30-10*i/12)-i*5,cy+sign*8+i*2) for i in range(13)],c,1.8 if sign==1 else 1)
arc(cx+20,cy-4,27,12,35,270,"#536376")
cx,cy,c=panel(1,2,"Фобос / страх","Парные рога + осыпающиеся осколки",colors[5])
line([(cx-34,cy-50),(cx-24,cy-18),(cx,cy-8),(cx+24,cy-18),(cx+34,cy-50)],c,2)
line([(cx,cy-43),(cx,cy-27)],c,2)
for i in range(6):
    a=i*2.399963;x=cx+math.cos(a)*38;y=cy+19+i*4
    line([(x,y),(x,y-9)],c,1)
cx,cy,c=panel(2,2,"Плутон / облако","Низкие разомкнутые струи, открытый центр",colors[7])
arc(cx,cy,115,49,18,285,"#765e91");arc(cx,cy-6,83,35,185,130,c)
for i in range(6):
    r=115*(.3+i*.105);arc(cx,cy-10-i*3,r,r*.42,i*67,120,c)

line([(42,1198),(1395,1198)],"#243042")
text(42,1211,"ReducedEffects: неподвижные поверхности, меньше деталей и движения; границы и контакт сохраняются.",16)
canvas.resize((1440,1260),Image.Resampling.LANCZOS).save(OUT/"planet-vfx-sheet.png")
print(OUT/"planet-vfx-sheet.png")
