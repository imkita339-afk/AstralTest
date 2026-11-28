"""Bake the tank's eight metal trim strips and packed optical variation map."""
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw


OUT = Path(__file__).resolve().parents[2]/'Assets/Astral/Art/Environment/Props-v2/Textures'
SIZE, ROW = 1024, 128
rng = np.random.default_rng(737014)


def field(width, height, columns, rows):
    # Periodic value noise. All strips wrap around the cylinder without a seam.
    knots = rng.normal(0, 1, (rows, columns))
    y, x = np.indices((height, width), dtype=float)
    x, y = x*columns/width, y*rows/height
    ix, iy = x.astype(int), y.astype(int)
    fx, fy = x-ix, y-iy
    fx, fy = fx*fx*(3-2*fx), fy*fy*(3-2*fy)
    upper = knots[iy,ix]*(1-fx)+knots[iy,(ix+1)%columns]*fx
    lower = knots[(iy+1)%rows,ix]*(1-fx)+knots[(iy+1)%rows,(ix+1)%columns]*fx
    return upper*(1-fy)+lower*fy


def lerp(a, b, amount):
    return a+(b-a)*amount


def ramp(lo, hi, x):
    t = np.clip((x-lo)/(hi-lo),0,1)
    return t*t*(3-2*t)


def pixels(rgb):
    return np.uint8(np.clip(rgb,0,1)*255+.5)


def stencil():
    plate=Image.new('L',(SIZE,ROW))
    draw=ImageDraw.Draw(plate)
    # Slotted paint stencil and two witness bars on opposite sides of the band.
    for x in (44, 554):
        y=64
        draw.polygon([(x,y-19),(x+10,y-19),(x-4,y+13),(x-14,y+13)],fill=230)
        draw.polygon([(x+15,y-19),(x+20,y-19),(x+6,y+13),(x+1,y+13)],fill=230)
        x+=30
        draw.rounded_rectangle((x,y-18,x+18,y+11),radius=4,outline=236,width=4)
        draw.rectangle((x+7,y-20,x+9,y-11),fill=0)
        draw.line([(x+24,y-16),(x+41,y-16),(x+28,y+11)],fill=236,width=4)
        draw.line([(x+48,y+9),(x+77,y+9)],fill=168,width=2)
    return np.asarray(plate,dtype=float)/255


def lid_patch(size):
    # Square UV island for the spun head; a circumferential trim strip would
    # stretch oxidation into radial streaks over this shallow, wide surface.
    y,x=np.indices((size,size),dtype=float)
    u,v=(x-size*.5)/(size*.475),(y-size*.5)/(size*.475)
    radius=np.sqrt(u*u+v*v)
    angle=np.arctan2(v,u)
    broad=field(size,size,8,8)
    medium=field(size,size,28,28)
    chips=field(size,size,110,110)
    grain=rng.normal(0,1,(size,size))
    rim=np.exp(-((radius-.947)/.028)**2)+.61*np.exp(-((radius-.25)/.035)**2)
    shoulder=np.exp(-((radius-.76)/.18)**2)
    handling=shoulder*ramp(-.38,.89,np.sin(angle*3+.65)+.45*medium)
    wear=.50*medium+.32*chips+.34*broad+.91*rim+.44*handling
    oxide=ramp(.50,1.04,wear)
    bare=ramp(.89,1.30,wear+.14*chips)
    scratches=Image.new('L',(size,size))
    pen=ImageDraw.Draw(scratches)
    for _ in range(80):
        a,b=rng.integers(0,size,2)
        direction=rng.uniform(0,np.pi*2)
        length=rng.uniform(2,16)
        pen.line((int(a),int(b),int(a+length*np.cos(direction)),int(b+length*np.sin(direction))),
                 fill=int(rng.integers(55,175)))
    scuff=np.asarray(scratches,dtype=float)/255
    turned=np.sin(radius*1050+medium*.4)*.012
    paint=np.array([151,92,61])/255*(1+.045*broad+.035*medium+.017*grain+turned)[:,:,None]
    rust=lerp(np.array([83,50,38])/255,np.array([134,78,50])/255,ramp(-1,1,chips)[:,:,None])
    rgb=lerp(paint,rust,oxide[:,:,None]*.85)
    rgb=lerp(rgb,np.array([133,142,145])/255,np.maximum(bare*.92,scuff*.66)[:,:,None])
    height=.075*medium+.065*chips+.026*grain+.75*turned-.59*oxide-.44*scuff
    dy,dx=np.gradient(height)
    norm=np.sqrt(1+dx*dx+dy*dy)
    normal=np.stack([-dx/norm,dy/norm,1/norm],axis=2)*.5+.5
    packed=np.zeros((size,size,4))
    packed[:,:,0]=lerp(lerp(.17,.07,oxide),.71,bare)
    packed[:,:,3]=np.clip(lerp(lerp(.56,.24,oxide),.66,bare)+.024*medium+.012*grain,0,1)
    return rgb,normal,packed


def bake_metal():
    # Albedo values are sRGB paint swatches. Rust pits, chipped bare steel and
    # face paint each have their own reflectance and smoothness.
    swatches=np.array([(64,72,77),(157,89,52),(113,122,128),(164,119,62),
                       (141,147,151),(36,43,45),(73,80,83),(168,119,52)],float)/255
    metal=[.40,.17,.24,.68,.67,.02,.50,.20]
    gloss=[.42,.48,.44,.62,.61,.23,.47,.43]
    color=np.empty((SIZE,SIZE,3))
    bump=np.empty_like(color)
    mask=np.zeros((SIZE,SIZE,4))
    y,x=np.indices((ROW,SIZE),dtype=float)
    marking=stencil()
    for row,base in enumerate(swatches):
        broad=field(SIZE,ROW,20,4)
        flecks=field(SIZE,ROW,132,18)+.53*field(SIZE,ROW,380,45)
        grain=rng.normal(0,1,(ROW,SIZE))
        dragged=field(SIZE,ROW,184,4)
        distance=np.minimum(y,ROW-1-y)/ROW
        edges=1-ramp(.03,.25,distance)
        worn=ramp(.67,1.26,.44*broad+.42*flecks+edges*.92)
        steel=ramp(1.17,1.46,.50*broad+.39*flecks+edges*.88)
        streaks=ramp(.53,1.35,dragged+.38*broad)*(.36+.64*(1-y/ROW))
        scratches=Image.new('L',(SIZE,ROW))
        pen=ImageDraw.Draw(scratches)
        for _ in range(42):
            a,b=rng.integers([0,0],[SIZE,ROW])
            length=int(rng.integers(4,34))
            pen.line((int(a),int(b),int(a)+length,int(b)+int(rng.integers(-4,5))),fill=int(rng.integers(55,185)))
        scratch=np.asarray(scratches,dtype=float)/255
        if row==5: # The inset gasket has mould grain and no exposed steel.
            worn*=0
            steel*=0
            scratch*=.14
            streaks*=.3
        rough_color=base[None,None,:]*(1+.066*broad+.042*flecks+.026*grain)[:,:,None]
        rough_color*=1-.19*streaks[:,:,None]
        rust=lerp(np.array([71,44,34])/255,np.array([134,76,43])/255,ramp(-1,1,flecks)[:,:,None])
        rgb=lerp(rough_color,rust,worn[:,:,None]*.88)
        exposed=np.array([144,151,151])/255 if row!=3 else np.array([199,157,90])/255
        rgb=lerp(rgb,exposed,np.maximum(steel*.94,scratch*.72)[:,:,None])
        paint=marking if row==2 else np.zeros_like(x)
        if row==7:
            diagonal=np.mod(x+.48*y,35)
            paint=((diagonal<11) & (((x>296)&(x<394))|((x>799)&(x<897)))).astype(float)
        paint=paint*(1-ramp(.04,1.05,flecks)*.87)
        ink=np.array([217,207,167])/255 if row==2 else np.array([56,59,57])/255
        rgb=lerp(rgb,ink,paint[:,:,None]*.85)
        height=.16*flecks+.045*grain-.86*worn-.51*scratch+.24*paint+.08*dragged
        dx=(np.roll(height,-1,1)-np.roll(height,1,1))*.43
        dy=(np.roll(height,-1,0)-np.roll(height,1,0))*.25
        denominator=np.sqrt(1+dx*dx+dy*dy)
        # PNG rows run downward, the normal texture's green axis runs upward.
        normals=np.stack([-dx/denominator,dy/denominator,1/denominator],axis=2)*.5+.5
        sl=slice(SIZE-(row+1)*ROW,SIZE-row*ROW)
        color[sl]=rgb
        bump[sl]=normals
        mask[sl,:,0]=lerp(lerp(metal[row],.08,worn),.76,steel)*(1-.79*paint)
        mask[sl,:,3]=np.clip(lerp(lerp(gloss[row],.21,worn),.66,steel)+grain*.025-.09*streaks,0,1)
    # Left 656 pixels hold the wrapping strips. The upper-right 352-pixel
    # island supplies an isotropic finish for the dome and its pressed ribs.
    cap_maps=lid_patch(352)
    for (suffix,data),cap in zip([('BaseColor',color),('Normal',bump),('MetallicSmoothness',mask)],cap_maps):
        atlas=Image.fromarray(pixels(data))
        strip=atlas.resize((648,SIZE),Image.Resampling.LANCZOS)
        atlas.paste(strip,(4,0))
        atlas.paste(strip.crop((644,0,648,SIZE)),(0,0))
        atlas.paste(strip.crop((0,0,4,SIZE)),(652,0))
        atlas.paste(Image.fromarray(pixels(cap)),(664,8))
        atlas.save(OUT/('env_v2_TankMetal_'+suffix+'.png'))


def bake_optics():
    size=512
    coarse=field(size,size,5,6)
    fine=field(size,size,19,22)
    cloud=.67*coarse+.30*fine+.13*field(size,size,54,56)
    folds=np.exp(-np.abs(cloud+.22*fine)*5.3)
    rubbed=field(size,size,120,7)*.56+field(size,size,35,4)*.34+field(size,size,220,27)*.12
    out=np.stack([ramp(-1.38,1.38,cloud),folds,ramp(-1.35,1.35,rubbed)],axis=2)
    Image.fromarray(pixels(out)).save(OUT/'env_v2_TankFlow.png')


if __name__=='__main__':
    bake_metal()
    bake_optics()
