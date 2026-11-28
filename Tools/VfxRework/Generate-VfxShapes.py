"""Author the actual faceted VFX meshes. Unity and offline review read the same JSON.
No Unity import/build is invoked; this only writes this workstream's resource.
"""
from pathlib import Path
import math
import json

ROOT = Path(__file__).resolve().parents[2]

class Part:
    def __init__(self, name):
        self.name=name;self.vertices=[];self.triangles=[];self.uv=[]
    def face(self, points, uv=None):
        n=len(self.vertices)
        self.vertices.extend(dict(x=x,y=y,z=z) for x,y,z in points)
        self.uv.extend(dict(x=u,y=v) for u,v in (uv or [(0,0),(1,0),(1,1),(0,1)][:len(points)]))
        for j in range(1,len(points)-1):self.triangles.extend((n,n+j,n+j+1))
    def data(self):return vars(self)

def profile(part, rings, sides=8):
    # Each ring is y, rx, rz, x offset, angle. Facets retain their own normals.
    rows=[]
    for y,rx,rz,offset,angle in rings:
        rows.append([(offset+math.cos(a+angle)*rx,y,math.sin(a+angle)*rz) for a in [j*math.tau/sides for j in range(sides)]])
    for j in range(len(rows)-1):
        for i in range(sides):
            k=(i+1)%sides
            part.face([rows[j][i],rows[j+1][i],rows[j+1][k],rows[j][k]],[(i/sides,j/(len(rows)-1)),(i/sides,(j+1)/(len(rows)-1)),(k/sides,(j+1)/(len(rows)-1)),(k/sides,j/(len(rows)-1))])
    part.face(list(reversed(rows[0])),[(0,0)]*sides)
    part.face(rows[-1],[(1,1)]*sides)

def seam(part, points, width):
    for a,b in zip(points,points[1:]):
        # Fine front-facing inlay with a physical width, not a separate floating line.
        part.face([(a[0]-width,a[1],a[2]),(a[0]+width,a[1],a[2]),(b[0]+width,b[1],b[2]),(b[0]-width,b[1],b[2])])

shapes=[]
stone,edge,bronze,ember=[Part(x) for x in ("mineral","bevel","bronze","ember")]
profile(stone,[(0,.10,.09,0,0),(.12,.12,.10,0,.10),(.33,.073,.065,.008,.05),(.92,.064,.055,-.008,-.04),(1.08,.16,.075,0,0),(1.24,.23,.095,0,0),(1.54,.185,.075,.012,0),(1.91,.095,.039,.018,0),(2.23,.002,.002,.012,0)],8)
for sign in (-1,1):
    points=[(sign*.16,1.08,-.044),(sign*.23,1.24,-.052),(sign*.185+.012,1.54,-.043),(sign*.095+.018,1.91,-.023),(.012,2.23,-.003)]
    for a,b in zip(points,points[1:]):
        edge.face([a,(a[0]*.78,a[1],a[2]-.022),(b[0]*.78,b[1],b[2]-.019),b])
        edge.face([(a[0],a[1],-a[2]),(b[0],b[1],-b[2]),(b[0]*.78,b[1],-b[2]+.019),(a[0]*.78,a[1],-a[2]+.022)])
for h,r in [(.13,.11),(.84,.08),(1.04,.155)]:
    profile(bronze,[(h-.025,r,.068,0,0),(h,r*1.09,.080,0,0),(h+.032,r,.068,0,0)],8)
seam(ember,[(0,.12,-.103),(.016,.36,-.066),(-.014,.54,-.062),(.012,.73,-.060),(0,.94,-.057),(.032,1.11,-.078),(-.008,1.33,-.097),(.046,1.55,-.074),(.035,1.86,-.043)],.010)
seam(ember,[(-.008,1.33,-.097),(-.08,1.39,-.09),(-.12,1.45,-.075)],.006)
# The inlay is physical geometry on both broad sides, visible with backface culling.
front_vertices=list(ember.vertices);front_uv=list(ember.uv);front_triangles=list(ember.triangles);offset=len(front_vertices)
ember.vertices.extend(dict(x=v['x'],y=v['y'],z=-v['z']) for v in front_vertices);ember.uv.extend(front_uv)
for i in range(0,len(front_triangles),3):ember.triangles.extend(offset+front_triangles[i+j] for j in (0,2,1))
for part in (edge,ember):
    for i in range(0,len(part.triangles),3):
        a,b,c=[part.vertices[part.triangles[i+j]] for j in range(3)]
        u=[b[k]-a[k] for k in ('x','y','z')];v=[c[k]-a[k] for k in ('x','y','z')]
        nx=u[1]*v[2]-u[2]*v[1];nz=u[0]*v[1]-u[1]*v[0]
        radial=nx*(a['x']+b['x']+c['x'])+nz*(a['z']+b['z']+c['z'])
        if radial<0:part.triangles[i+1],part.triangles[i+2]=part.triangles[i+2],part.triangles[i+1]
shapes.append(dict(id="mars-lance",parts=[p.data() for p in [stone,edge,bronze,ember]]))

for name,rows in [
    ("frost-shard",[(0,.055,.045,0,0),(.10,.115,.057,-.02,0),(.28,.07,.032,.025,.15),(.53,.002,.002,.12,.2)]),
    ("mineral-chip",[(-.12,.04,.05,0,0),(0,.14,.09,.02,.12),(.19,.07,.05,-.025,-.15),(.30,.001,.001,.015,0)]),
    ("fear-talon",[(0,.06,.035,0,0),(.14,.11,.042,.035,.12),(.36,.075,.025,.015,.05),(.58,.002,.001,-.14,0)]),
    ("comet-core",[(-.20,.01,.01,0,0),(-.12,.14,.13,0,.1),(0,.21,.17,0,0),(.15,.12,.13,.02,-.2),(.25,.001,.001,.025,0)])
]:
    part=Part("mineral");profile(part,rows,7 if name=="mineral-chip" else 8)
    shapes.append(dict(id=name,parts=[part.data()]))

out=ROOT/"Assets/Astral/Resources/PlanetVfxV2/Shapes.json"
out.write_text(json.dumps(dict(shapes=shapes),separators=(',',':')),encoding="utf-8")
print(out)
print({s['id']:sum(len(p['triangles'])//3 for p in s['parts']) for s in shapes})
