"""Rebuild visual-only map props with python tools/map_props.py."""
from itertools import product
import numpy as np
from scipy.spatial.transform import Rotation
from map_glb import Model, UP, radial

WOOD, DARK, PAINT, IRON = "925e39", "503425", "566242", "292f33"
SIDES = (-1, 1)


def stones():
    for seed, (name, budget, color, sizes) in enumerate([
        ("boulder_moss",80,"777570",[(1,.94,.87)]),
        ("sandstone_step",84,"af6642",[(1.2,.53,.9),(1,.36,.78),(.76,.27,.68)]),
        ("granite_split",88,"85858a",[(.61,1,.95),(.47,.74,.85)]),
        ("shale_red",40,"994f37",[(.39,.17,.27)]*4),
        ("scree_patch",52,"8e8982",[(.44,.25,.31)]*5)]):
        m = Model(50+seed)
        for i, size in enumerate(sizes):
            n = budget//(2*len(sizes))+2
            # Stratified points over a sphere, flattened into angular slabs.
            y = np.linspace(-1,1,n)
            cloud = np.array([radial(j*2.4)*np.sqrt(1-h*h)+UP*h for j,h in enumerate(y)])
            points = np.clip(cloud, -.81,.81)*m.rng.uniform(.89,1.1,(n,1))*size
            center = [[0,.23,0],[.08*i,.52*i,0],[i*1.01-.49,.27,0]][seed] if seed < 3 else radial(i*2.4)*.26*i
            m.hull(points+center, color, moss=seed == 0)
        m.save(name,budget)


def plants():
    for i, (name, color, count, h, width) in enumerate([
        ("grass_meadow","869148",7,.72,.07), ("grass_straw","c1a05b",6,.61,.06),
        ("grass_alpine","778446",6,.46,.085), ("fern_patch","53733d",8,.72,.17),
        ("juniper_low","405d46",12,.95,.32), ("scrub_dry","967742",7,1.31,.14)]):
        m = Model(80+i)
        for j in range(count):
            d, side = radial(j*2.4), radial(j*2.4+1.57)*width
            root = d*m.rng.uniform(.03,.24)-UP*.13
            tip = root + d*m.rng.uniform(.22,.91)*h + UP*h*m.rng.uniform(.58,1.19)
            mid = (root+tip)*.5 + UP*h*.29
            points = [root, tip, mid-side, mid+side]
            if 3 <= i < 5:
                points.append(mid-UP*.24+d*.17)
            m.hull(points,color if j%3 else ("bd995d" if i==5 else "9a9955" if i<4 else "627448"))
        m.save(name, [28,24,24,48,72,28][i])
    for fork in [True,False]:
        m = Model(71+fork)
        green = "65793e"
        h = 5.5 if fork else 3.8
        m.tube((0,0,0),(0,h,0),.38,.29,green,5)
        m.tube((0,h,0),(0,h+.23,0),.29,.13,"839251",4)
        for s in (SIDES if fork else [1]):
            y = h*(.42+.08*s)
            m.tube((0,y,0),(s,y+.29,0),.24,.21,green,4)
            m.tube((s,y+.1,0),(s,y+1.78-.24*s,0),.23,.15,"708249",4)
        m.save("cactus_fork" if fork else "cactus_hook",76 if fork else 52)


def alpine():
    # Interlocking faceted crowns. Each ring with two poles costs eight faces.
    for seed, (name, shade, light, height, spread) in enumerate([
        ("juniper_spread", "304e48", "496958", 1.12, .87),
        ("alpine_scrub", "465333", "687342", 1.52, .68),
        ("heather", "534839", "83536a", .71, .76),
        ("dwarf_pine", "203f39", "355746", 2.15, .73),
    ]):
        m = Model(250+seed)
        for j in range(5):
            d = radial(j*2.4)
            center = d*spread*(.88 if j else 0)
            h = height*(1 if not j else m.rng.uniform(.52, .87))
            pine = name == "dwarf_pine"
            ring = [center + radial(j+i*np.pi/2)*m.rng.uniform(.56, .87)
                    + UP*h*(.23 if pine else .54) for i in range(4)]
            tip = center + UP*h + (np.array([.38, 0, .1]) if pine else d*.28)
            m.hull([center*.67-UP*.24, tip, *ring], light if j%2 == 0 else shade)
        m.save(name, 40)

    m = Model(261)
    for j in range(5):
        d = radial(j*2.4)
        side = radial(j*2.4+1.57)*.13
        bud = d*(.16+.13*j)+UP*m.rng.uniform(.36, .68)
        mid = bud*.59
        m.hull([d*.21-UP*.14, mid-side, mid+side+d*.09, bud], "52623c")
        m.hull([bud-UP*.12, bud-side, bud+side, bud+d*.15+UP*.07],
               "96657b" if j%2 else "ac915e")
    m.save("alpine_bloom", 40)


def wood():
    m = Model(90)
    for i in range(4):
        d = radial(2*i)*.68
        m.tube(-d+UP*.04,d+UP*(.08*i),.063,.03,DARK,3)
    m.save("twig_litter",36)
    m = Model(91)
    m.tube((-3,.29,0),(3,.19,0),.43,.22,DARK,9,cut="bf925b")
    for j in range(5):
        d = radial(j*2.4)
        a = np.array([j-2,.26,0])
        m.tube(a,a+d*.93+UP*.57,.15,.062,WOOD,4,cut="ce9d61")
    m.tube((-3.02,.29,0),(-3.04,.29,0),.26,.26,WOOD,5)
    m.save("fallen_pine",110)


def box(m, center, size, color, tilt=0, bevel=False):
    half = np.array(size)*.5
    signs = np.array(list(product(SIDES,repeat=3)))
    points = signs*half
    if bevel:
        # Clip the four long edges.
        points = np.vstack([signs*(half-[0,.026,0]), signs*(half-[0,0,.026])])
    m.hull(Rotation.from_euler("z",tilt).apply(points)+center,color,wear=bevel)


def fences():
    for i, name in enumerate(["split","canvas","pass"]):
        m = Model(100+i)
        w = 2 if not i else 1.5
        for s in SIDES:
            x = s*(w-.12)
            m.tube((x,-.44,0),(x,1.57+.06*s,0),.145,.109,DARK,5,cut="bb935f")
            m.tube((x,1.13,0),(x,1.24,0),.15,.15,IRON,4)
        if i==0:
            box(m,(0,.57,.1),(4,.17,.13),WOOD,bevel=True)
            for s in SIDES:
                box(m,(s*1.19,1.1,.12),(1.6,.18,.13),WOOD,.16*s,True)
        elif i==1:
            box(m,(0,1.28,0),(3,.095,.095),WOOD)
            for j in range(3):
                box(m,(j*.83-.83,.85+.08*j,.08),(.84,.9-.16*j,.045),"97815b",j*.04)
        else:
            for y in [.49,1.17]:
                m.tube((-w,y,.12),(w,y,.12),.096,.076,WOOD,6)
            box(m,(0,.84,-.12),(2.77,.11,.08),DARK,.31)
        m.save("fence_"+name,[144,112,128][i])


def wreck(kind, budget):
    m = Model(budget)
    cart, truck = kind=="cart", kind=="truck"
    length = 2.6 if cart else 5.6 if truck else 3.8
    for s in SIDES:
        box(m,(0,.49,s*.68),(length,.21,.17),DARK if cart else IRON,bevel=True)
        if not truck:
            for j in range(3):
                box(m,(.13*j,.87+.23*j,s*.83),(length-.32*j,.21,.09),
                    WOOD if cart else PAINT,s*j*.053,j==2)
        else:
            box(m,(-1.6,.92,s*.74),(1.64,.26,.45),PAINT,.12,True)
            box(m,(1.55,.29,s*.69),(1.29,.12,.19),"85462d",.09)
    for x in np.linspace(-length*.44,length*.44,5):
        box(m,(x,.65,0),(.17 if truck else length*.19,.12,1.7),WOOD if cart else PAINT)
    for x in ([-1.71,1.61] if truck else [0]):
        for s in SIDES:
            y = .41+.17*s
            m.tube((x,.39,0),(x,y,s*1.16),.117,.09,IRON,4)
            if cart and s==1:
                for j in range(3):
                    box(m,(0,y,1.03),(.88,.067,.07),DARK,j*1.04)
                for j in range(4):
                    box(m,(.49*np.cos(j*.6),y+.49*np.sin(j*.6),1.03),
                        (.32,.082,.11),WOOD,j*.6+1.57)
            else:
                m.tube((x,y,s*.85),(x,y,s*1.19),.54,.51,"211e19" if not cart else DARK,11)
            m.tube((x,y,s*1.18),(x,y,s*1.25),.27,.21,"b38b46" if cart else PAINT,7)
    if truck:
        box(m,(-2,.96,0),(1.13,.87,1.02),IRON,-.08,True)
        for j in range(5):
            box(m,(-2.61,.95,.16*j-.32),(.12,.67,.06),"766854",-.08)
    else:
        box(m,(-length*.59,.42,0),(1.82,.14,.15),DARK,.17,True)
    # Roll onto one side or bury the chassis in sand.
    pos, normals, colors, uv = map(np.array,zip(*m.faces))
    rot = Rotation.from_euler("x",1.94 if cart else .15)
    pos = rot.apply(pos)
    pos[:,1] -= pos[:,1].min()+(.39 if truck else .09)
    m.faces = list(zip(pos,rot.apply(normals),colors,uv))
    m.save(kind+("_husk" if truck else "_wreck"),budget)



def formations():
    for biome, color in enumerate(["797966", "898892", "b46a43"]):
        for kind, parts in {
            "slab": [(0,0,4,5,2), (-2,.9,2.4,2.7,1.7), (3,1,1.6,1.6,1.2)],
            "spire": [(0,0,2.2,10,1.9), (1.9,.4,1.3,6,1.3), (-1,.9,2,2,1.6)],
            "cluster": [(0,0,2.5,3,2), (-2,1,1.8,2,1.3), (2,-1,2,1.7,1.5),
                        (3,1,1,1,1), (-2,-1,1.2,1.3,1)]
        }.items():
            m = Model(200+len(kind))
            for x,z,w,h,d in parts:
                points = []
                for y,r in [(-2.2,1.1), (h*.68,.95), (h,.67)]:
                    for j in range(7):
                        v = radial(j*np.pi*2/7)*r*m.rng.uniform(.82,1.14)
                        points.append([x+w*v[0]+y*.09, y+h*.09*v[0], z+d*v[2]])
                m.hull(points, color, moss=biome == 0)
            m.save(kind+"_"+["moss","granite","red"][biome], 190)


def deadwood():
    for i,(name,length,r) in enumerate([("log_snap",3,.31),("log_root",7,.44),("log_dry",4,.22)]):
        m = Model(230+i)
        bark = [DARK,"594132","927052"][i]
        a = np.array([-length/2,r*.74,0])
        m.tube(a,(length/2,r*.49,0),r,r*.53,bark,8,cut="c99862")
        for j in range(4):
            t = a + [length*(.23+.19*j),-.05,0]
            m.tube(t,t+[.42,.25+j*.09,(-1)**j*.59],r*.4,.045,bark,4,cut="ba915c")
        if i == 0:
            m.tube((-1.5,-.2,.69),(-1.5,.75,.69),.38,.28,bark,7,cut="bd955f")
            for j in range(3):
                t = radial(j*2.1)*.19+[-1.5,.68,.69]
                m.tube(t,t+UP*(.24+j*.1),.12,.025,WOOD,4)
        if i == 1:
            m.tube(a-[.19,0,0],a+[.19,0,0],.93,.74,"433126",9)
            for j in range(7):
                t = np.array([-.44,np.sin(j*.85),np.cos(j*.85)])
                m.tube(a+t*.51,a+t*m.rng.uniform(1,1.52),.2,.05,bark,5)
        m.save(name,224)


def earthworks():
    # Three metre modules along X. The elbow turns 30 degrees around its midpoint.
    for k,name in enumerate(["ditch","elbow","end","breach","collapse","gully","foxhole"]):
        m = Model(250+k)
        if k == 6:
            m.tube((0,-.15,0),(0,.064,0),1.2,1.1,"2b211b",12)
            for j in range(11):
                m.tube(radial(j*.57),radial((j+1)*.57),.22,.25,"785a3c",5)
        else:
            rows = []
            for j in range(5):
                x = .75*(j-2)
                angle = np.sign(x)*np.pi*{1: 1/12, 5: 1/24}.get(k, 0)
                width = (1.08 if j in (0,4) else m.rng.uniform(.74,1.28)) if k==5 else 1
                row = []
                for z,y in [(-1.2,-.14),(-.83,.41),(-.61,.12),(-.44,.065),
                            (.44,.065),(.61,.12),(.83,.41),(1.2,-.14)]:
                    if y>.4:
                        y *= m.rng.uniform(.78,1.2)
                        if k==5 or (k==3 and z<0 and j in (1,2,3)) or (k==4 and z>0 and j<4):
                            y *= .29
                    u = z*width
                    row.append([x*np.cos(angle)-u*np.sin(angle),y,x*np.sin(angle)+u*np.cos(angle)])
                rows.append(row)
            for left,right in zip(rows,rows[1:]):
                for j,color in enumerate(["806346","654932","473122","291e18","473122","654932","806346"]):
                    if k==5:
                        color = ["846b52","6a513c","503e32","392e26"][min(j,6-j)]
                    m.face([left[j],left[j+1],right[j]],color)
                    m.face([right[j],left[j+1],right[j+1]],color)
            if k==2:
                for j in range(3):
                    box(m,(1.24,.19,(j-1)*.58),(.49,.34,.62),"a18b60",.05,True)
                for j in SIDES:
                    box(m,(1.23,.47,j*.29),(.45,.27,.61),"90805c",-.08,True)
            if k in (3,4):
                for j in range(4):
                    box(m,(j*.36-.55,.12,(-1 if k==3 else 1)*.38),(.48,.22,.59),
                        "76553b" if j%2 else WOOD,j*.17)
        m.save(name,256)


if __name__ == "__main__":
    stones()
    plants()
    alpine()
    wood()
    fences()
    wreck("cart",480)
    wreck("truck",620)
    wreck("trailer",520)
    formations()
    deadwood()
    earthworks()
