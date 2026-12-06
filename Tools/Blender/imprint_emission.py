"""Bake eyes and amethyst veins on the two summon atlases from their original UVs."""
import json
import struct
from pathlib import Path

import numpy as np
from PIL import Image, ImageFilter


def eye_regions(source, size):
    data = source.read_bytes()
    length = struct.unpack_from('<I', data, 12)[0]
    doc = json.loads(data[20:20+length])
    blob = memoryview(data)[28+length:]

    def array(index):
        a = doc['accessors'][index]
        view = doc['bufferViews'][a['bufferView']]
        cols = {'SCALAR': 1, 'VEC2': 2, 'VEC3': 3}[a['type']]
        dtype = np.dtype({5121: 'u1', 5123: '<u2', 5125: '<u4', 5126: '<f4'}[a['componentType']])
        return np.ndarray((a['count'], cols), dtype, buffer=blob,
            offset=view.get('byteOffset', 0)+a.get('byteOffset', 0),
            strides=(view.get('byteStride', cols*dtype.itemsize), dtype.itemsize))

    primitive = doc['meshes'][0]['primitives'][0]
    xyz = array(primitive['attributes']['POSITION'])
    uv = array(primitive['attributes']['TEXCOORD_0']) * np.array(size)
    triangles = array(primitive['indices']).reshape(-1, 3)
    x, y, z = xyz.T
    # Each eye has its own volume in model bounds. Their projections do not
    # coincide on the asymmetrical source sculpts, particularly on the Guardian.
    if source.stem == 'Sentries':
        high, left = y > .4, x < -.065
        regions = [(high & left, (.898,.433,.744), (.933,.453,.392), (.084,.081,.132)),
                   (high & ~left, (.782,.721,.380), (.757,.718,.709), (.069,.044,.078)),
                   (~high & left, (.746,.721,.410), (.739,.715,.651), (.049,.040,.082)),
                   (~high & ~left & (z<.04), (.873,.535,.400), (.874,.534,.618), (.046,.051,.056))]
    else:
        high, left = y > .41, x < -.04
        regions = [(high & left, (.951,.721,.659), (.951,.721,.354), (.024,.031,.13)),
                   (high & ~left, (.907,.715,.345), (.908,.715,.655), (.036,.025,.113)),
                   (~high & left, (.947,.678,.373), (.947,.678,.623), (.026,.038,.098))]
    mask = np.zeros(size[::-1], dtype=np.uint8)
    for selected, left_eye, right_eye, radius in regions:
        points = xyz[selected]
        lo, hi = points.min(0), points.max(0)
        faces = triangles[np.all(selected[triangles], axis=1)]
        local = (xyz-lo)/(hi-lo)/radius
        eyes = np.array([left_eye, right_eye])/radius
        tri = local[faces]
        near = np.any([np.all((tri.min(1)<=eye+1) & (tri.max(1)>=eye-1), axis=1) for eye in eyes], axis=0)
        for indices in faces[near]:
            a, b, c = uv[indices]
            bbox = uv[indices]
            left_px, top_px = np.maximum(0,np.floor(bbox.min(0)).astype(int))
            right_px, bottom_px = np.minimum(size,np.ceil(bbox.max(0)).astype(int))
            ab, ac = b-a, c-a
            det = ab[0]*ac[1]-ac[0]*ab[1]
            if abs(det)<.01 or left_px>=right_px or top_px>=bottom_px:
                continue
            yy, xx = np.ogrid[top_px:bottom_px,left_px:right_px]
            dx, dy = xx+.5-a[0], yy+.5-a[1]
            s, t = (dx*ac[1]-dy*ac[0])/det, (dy*ab[0]-dx*ab[1])/det
            p, q, r = local[indices]
            coords = p+s[:,:,None]*(q-p)+t[:,:,None]*(r-p)
            eye_pixels = np.any([np.sum((coords-eye)**2, axis=2)<=1 for eye in eyes], axis=0)
            inside = (s>=0) & (t>=0) & (s+t<=1) & eye_pixels
            mask[top_px:bottom_px,left_px:right_px][inside] = 255
    return np.asarray(Image.fromarray(mask).filter(ImageFilter.MaxFilter(3)), dtype=np.float32)/255


def ramp(lo, hi, value):
    t = np.clip((value-lo)/(hi-lo), 0, 1)
    return t*t*(3-2*t)


def bake_emission(source, folder):
    image = Image.open(folder/'Color.jpg').convert('RGB')
    rgb = np.asarray(image, dtype=np.float32)/255
    r, g, b = rgb.transpose(2, 0, 1)
    high, low = rgb.max(2), rgb.min(2)
    violet = ramp(.16, .43, (np.minimum(r,b)-g)/(high+.02)) * ramp(.78, 1.01, b/(r+.015))
    neighborhood = Image.fromarray(np.uint8(violet*255)).filter(ImageFilter.GaussianBlur(2.4))
    field = np.asarray(neighborhood, dtype=np.float32)/255
    eyes = eye_regions(source, image.size) * ramp(.48, .82, low) * (1-ramp(.14, .36, high-low))
    # Preserve the atlas filaments and star specks, including bright neutral flecks surrounded by violet.
    surroundings = Image.fromarray(np.uint8(high*255)).filter(ImageFilter.GaussianBlur(4))
    contrast = high-np.asarray(surroundings, dtype=np.float32)/255
    filaments = ramp(.022,.14,contrast)*ramp(.23,.64,high)
    nebula = violet*(.055+.42*ramp(.16,.76,high)+.40*filaments)
    stars = ramp(.55,.86,high)*ramp(.38,.70,low)*ramp(.33,.69,field)
    values = np.stack((.53*nebula+.85*stars, .12*nebula+.55*stars, .93*nebula+stars), axis=2)
    values = np.maximum(values, eyes[:,:,None]*np.array([.93,.96,1.], dtype=np.float32))
    Image.fromarray(np.uint8(np.clip(values,0,1)*255)).save(folder/'Emission.png', optimize=True)


if __name__ == '__main__':
    root = Path(__file__).resolve().parents[2]
    for family in ['Sentries', 'Hounds']:
        bake_emission(root/'SourceArt/ImprintSummons'/(family+'.glb'), root/'Assets/Astral/Art/Summons/Imprint'/family)
