"""Assemble clearly labelled report boards from real mesh renders, not new art."""
from pathlib import Path
import json, hashlib
from PIL import Image, ImageDraw, ImageFont

ROOT=Path(__file__).resolve().parents[2]
PRE=ROOT/'Docs/Previews/EnvironmentProps-v2'
ART=ROOT/'Assets/Astral/Art/Environment/Props-v2'
manifest=json.loads((ART/'manifest.json').read_text())
stats={p['id']:p for p in manifest['families']}
FONT=Path('C:/Windows/Fonts/segoeui.ttf');BOLD=Path('C:/Windows/Fonts/seguisb.ttf')


def font(size,bold=False):return ImageFont.truetype(str(BOLD if bold else FONT),size)
def fit(canvas,path,box):
    im=Image.open(path).convert('RGB');im.thumbnail((box[2]-box[0],box[3]-box[1]),Image.Resampling.LANCZOS)
    canvas.paste(im,(box[0]+(box[2]-box[0]-im.width)//2,box[1]+(box[3]-box[1]-im.height)//2))
def label(draw,xy,text,size=23,bold=False,fill='#eef0f4'):draw.text(xy,text,font=font(size,bold),fill=fill)


layout=[['RockCluster','Sarcophagus','CrystalCluster','StellarRemnant'],
        ['GiantMushroom','MushroomCluster','MyceliumRock',None],
        ['BrokenDuct','WasteTank','ScrapHeap',None],
        ['Beacon','TowerPillar','TowerArcade',None]]
board=Image.new('RGB',(2048,1980),'#171c24');draw=ImageDraw.Draw(board)
label(draw,(30,15),'ASTRAL / ENVIRONMENT PROPS V2',38,True)
label(draw,(30,65),'13 exported game meshes  |  neutral studio, emission off  |  BLENDER preview, not gameplay',22)
for row,ids in enumerate(layout):
    for col,id in enumerate(ids):
        x=col*512;y=115+row*460
        if id:
            fit(board,PRE/(id+'-three-quarter.png'),(x+8,y,x+504,y+397))
            label(draw,(x+17,y+404),id,24,True)
            s=stats[id];label(draw,(x+17,y+436),str(s['triangles'])+' tris / '+str(s['material_groups'])+' material groups',18,fill='#bac7d4')
        elif col==3:
            text={1:['MYCELIUM','Thick cap + gills','Surface-attached roots','Separate moss and stone'],
                  2:['WASTE CHUTE','Hollow ducts + flanges','Glass + contained fill','Designed inert salvage'],
                  3:['SHARED TOWER','Ground-centred pivots','13 visual references bound','ColliderSize / RNG preserved']}[row]
            for i,t in enumerate(text):label(draw,(x+30,y+100+i*45),t,26 if not i else 22,not i)
board.save(PRE/'EnvironmentProps-v2-Overview.png')

compare=Image.new('RGB',(1920,1450),'#171c24');draw=ImageDraw.Draw(compare)
label(draw,(25,14),'GEOMETRY / SAVED OLD FBX  ->  NEW NATIVE MESH',32,True)
label(draw,(25,58),'Same neutral clay, light and camera per pair. Blender renders; no bloom or emission.',22)
ids=['Sarcophagus','StellarRemnant','GiantMushroom','BrokenDuct','WasteTank','ScrapHeap']
for i,id in enumerate(ids):
    x=(i%2)*960;y=105+(i//2)*445
    label(draw,(x+15,y),id,25,True)
    for j,kind in enumerate(('before','after')):
        fit(compare,PRE/(id+'-'+kind+'-clay.png'),(x+5+j*480,y+37,x+475+j*480,y+414))
        label(draw,(x+18+j*480,y+415),'OLD' if kind=='before' else 'V2',20,True)
compare.save(PRE/'Geometry-before-after.png')

orthos=Image.new('RGB',(1920,1640),'#171c24');draw=ImageDraw.Draw(orthos)
label(draw,(25,12),'ORTHOGRAPHIC FRONT / SIDE — ALL 13 NATIVE FAMILIES',30,True)
for i,id in enumerate(stats):
    x=(i%3)*640;y=65+(i//3)*310
    label(draw,(x+12,y),id,22,True)
    for j,view in enumerate(('front','side')):
        fit(orthos,PRE/(id+'-'+view+'.png'),(x+3+j*320,y+30,x+317+j*320,y+291))
orthos.save(PRE/'Orthographic-front-side.png')

game=Image.new('RGB',(1920,2110),'#171c24');draw=ImageDraw.Draw(game)
label(draw,(25,12),'ORBITCAMERA PARAMETERS / BLENDER NATIVE-MESH PREVIEW',30,True)
label(draw,(25,53),'Not gameplay. Subject distances fit individual forms; no scene layout claim.',21)
for i,id in enumerate(stats):
    x=(i%3)*640;y=92+(i//3)*400
    fit(game,PRE/(id+'-game-camera-blender.png'),(x+3,y,x+637,y+357))
    label(draw,(x+12,y+362),id,22,True)
game.save(PRE/'GameCamera-blender-Overview.png')

references=[('Cemetery','star-cemetery-reference.png',['RockCluster','Sarcophagus','CrystalCluster','StellarRemnant']),
            ('Mycelium','mycelium-reference.png',['GiantMushroom','MushroomCluster','MyceliumRock']),
            ('WasteChute','waste-chute-reference.png',['BrokenDuct','WasteTank','ScrapHeap'])]
for name,reference,ids in references:
    refboard=Image.new('RGB',(1920,1590),'#171c24');draw=ImageDraw.Draw(refboard)
    label(draw,(25,15),'REFERENCE -> EXPORTED 3D / '+name.upper(),32,True)
    label(draw,(25,58),'TOP: supplied user reference (not gameplay). BELOW: new native meshes in neutral Blender light.',21)
    fit(refboard,ROOT/'Docs/Concepts/Environment'/reference,(160,95,1760,995))
    width=1920//len(ids)
    for i,id in enumerate(ids):
        x=i*width;fit(refboard,PRE/(id+'-three-quarter.png'),(x+6,1020,x+width-6,1530))
        label(draw,(x+17,1543),id,24,True)
    refboard.save(PRE/('Reference-to-models-'+name+'.png'))

checks=[]
for family in manifest['families']:
    id=family['id']
    for view in ('front','side','three-quarter','game-camera-blender'):
        path=PRE/(id+'-'+view+'.png')
        with Image.open(path) as im:
            im.verify()
        checks.append({'file':path.name,'sha256':hashlib.sha256(path.read_bytes()).hexdigest()})
for path in sorted(PRE.glob('*.png')):
    with Image.open(path) as im:im.verify()
report={'status':'PASS','required_views_verified':len(checks),'all_png_count':len(list(PRE.glob('*.png'))),
        'all_png_verified':True,'unity_gameplay_capture':False,'files':checks,
        'mesh_sources_sha256':{p.name:hashlib.sha256(p.read_bytes()).hexdigest() for p in sorted((ART/'Models').glob('*.mesh.json'))}}
(PRE/'preview-package-verification.json').write_text(json.dumps(report,indent=2)+'\n')
print('PREVIEW PACKAGE PASS:',report['all_png_count'],'PNGs;',len(checks),'required model views; reference/old-new boards saved')
