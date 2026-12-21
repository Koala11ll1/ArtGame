"""Run python tools/base_props.py with numpy and scipy. Y up, gate and bunker face +Z."""
from math import cos, sin, tau
from itertools import product

import numpy as np

from map_glb import Model, radial, UP

# Placement envelopes in metres and maximum triangles. No source assets are read.
LIMITS = {
    "ammo_box": (1.242066, .436201, .519778, 1824),
    "ammo_lid": (1.202558, .051607, .472885, 874),
    "crate": (1.564, .738246, 1.027676, 4516),
    "crate_old": (1.355862, .420261, .61888, 220),
    "jerrycan": (.350294, .454135, .170464, 1250),
    "mine": (.31255, .063505, .31255, 764),
    "barricade_concrete": (2.800239, 1.397441, .55989, 112),
    "barricade_stone": (1.242662, 1.334716, 1.242662, 70),
    "sandbags": (6.156464, .972141, .9118, 1520),
    "bunker": (35.009164, 10.996592, 26.761538, 22385),
    "castle_gate": (12.965493, 11.686996, 9.654483, 13542),
    "castle_keep": (11.346304, 16.192679, 13.421123, 10958),
    "castle_tower": (8.8, 13, 8.8, 1739),
}
FOOT = {
    "ammo_lid": (0, 0, -.0001675), "jerrycan": (.000002, .000055, 0),
    "sandbags": (0, .000558, 0), "bunker": (.000001, .012205, .000005),
    "castle_gate": (-.0052385, -.000001, 1.5971945),
    "castle_keep": (-.009425, -.001992, -1.0891935),
    "castle_tower": (0, -.000001, -.000001),
}
SIDES = (-1, 1)
IRON, STEEL, GOLD, BLACK = "34383a", "83837a", "d7a648", "14171b"
WOOD, CEDAR, OAK, OLIVE = "845836", "a57948", "543a2a", "586044"
STONE, CAP, DARK = "706b64", "92897a", "514f4c"


class Prop(Model):
    def __init__(self, name):
        super().__init__(sum(name.encode()))
        self.name = name
        self.surfaces = []

    def surface(self, key):
        self.surfaces.append((key, len(self.faces)))

    def export(self):
        w, h, d, budget = LIMITS[self.name]
        pos, normal, colors, uv = map(np.array, zip(*self.faces))
        scale = np.array([w, h, d]) / np.ptp(pos, axis=0)
        pos = (pos-pos.min(0))*scale + FOOT.get(self.name, (0, 0, 0)) - [w/2, 0, d/2]
        normal /= scale
        normal /= np.linalg.norm(normal, axis=1)[:, None]
        self.faces = list(zip(pos, normal, colors, uv))
        if not self.surfaces:
            self.surface(self.name)
        self.save(self.name, budget, surfaces=self.surfaces)

    def box(self, color, x, y, z, w, h, d, bevel=0, yaw=0, roll=0):
        """Centred block, optionally with a lighter bevel around both broad rims."""
        points = []
        for sy in SIDES:
            for inset, lift in ([(0, bevel), (bevel, 0)] if bevel else [(0, 0)]):
                for sx, sz in product(SIDES, repeat=2):
                    a, b, c = sx*(w/2-inset), sy*(h/2-lift), sz*(d/2-inset)
                    a, b = a*cos(roll)-b*sin(roll), b*cos(roll)+a*sin(roll)
                    points.append([x+a*cos(yaw)-c*sin(yaw), y+b, z+c*cos(yaw)+a*sin(yaw)])
        self.hull(points, color, wear=bool(bevel))


def supplies():
    for name in ("ammo_box", "ammo_lid", "crate", "crate_old"):
        m = Prop(name)
        box = m.box
        if name == "ammo_lid":
            for j in range(5):
                box((OLIVE, "63694a")[j % 2], 0, .019, (j-2)*.1, 1.2, .038, .099, .003)
            for x in (-.43, .43):
                box(IRON, x, .044, 0, .075, .012, .5, .003)
                for z in (-.19, .19):
                    m.tube([x,.05,z], [x,.054,z], .012, .009, STEEL, 6)
        elif name == "ammo_box":
            box(OAK, 0,.022,0, 1.16,.044,.46)
            for s in SIDES:
                box(OLIVE, s*.567,.235,0, .036,.39,.414,.005)
                for row in range(3):
                    box(("464e37", OLIVE, "63694a")[row], 0,.106+row*.13,s*.223,
                        1.17,.13,.032,.004)
                for x in (-.42,.42):
                    box(IRON, x,.214,s*.242, .068,.418,.014,.004)
                    box(STEEL, x,.37,s*.251, .091,.083,.012,.003)
                    box(GOLD, x,.38,s*.259, .045,.031,.009)
                for z in (-.088,.088):
                    box(IRON, s*.595,.26,z, .032,.06,.02)
                box(STEEL, s*.61,.26,0, .022,.03,.20,.006)
        elif name == "crate_old":
            for j in range(4):
                box((WOOD,OAK,CEDAR,WOOD)[j], 0,.2,(j-1.5)*.146, 1.32,.4,.144)
            for s in SIDES:
                box(IRON, s*.48,.2,0, .072,.42,.62)
                for x in (-.625,.625):
                    box(CEDAR, x,.2,s*.297, .1,.395,.018)
                box(WOOD, 0,.2,s*.298, 1.17,.072,.02, roll=s*.26)
        else:
            box(OAK, 0,.36,0, 1.48,.68,.94)
            for j in range(6):
                box((WOOD,CEDAR)[j % 2], 0,.705,(j-2.5)*.157, 1.49,.045,.155,.006)
            for s in SIDES:
                for j in range(4):
                    box((WOOD,"94683d")[j % 2], 0,.1+j*.177,s*.473, 1.49,.175,.038,.006)
                for x in (-.69,.69):
                    box(IRON, x,.37,s*.495, .12,.74,.04,.009)
                    for y in (.075,.665):
                        m.tube([x,y,s*.515], [x,y,s*.527], .023,.016, STEEL, 6)
                box(CEDAR, 0,.37,s*.502, 1.35,.105,.036,.008, roll=s*.44)
                for z in (-.32,.32):
                    box(OLIVE, s*.754,.37,z, .05,.73,.106,.009)
                box(IRON, s*.758,.46,0, .04,.122,.37,.013)
                box(STEEL, s*.778,.49,0, .024,.045,.304,.007)
        m.export()


def equipment():
    m = Prop("jerrycan")
    m.box(OLIVE, 0,.185,0, .34,.37,.15,.025)
    for y in (.023,.327):
        m.box("434b38", 0,y,0, .35,.032,.163,.006)
    for s in SIDES:
        for angle in (-.8,.8):
            m.box("747a57", 0,.18,s*.075, .308,.021,.015,.006, roll=angle)
    for z in (-.045,0,.045):
        for x in (-.027,.124):
            m.box(OLIVE, x,.397,z, .027,.087,.021,.004)
        m.box(OLIVE, .049,.435,z, .18,.029,.022,.006)
    m.tube([-.107,.36,0],[-.107,.4,0],.053,.042,IRON,10)
    m.tube([-.107,.397,0],[-.107,.419,0],.047,.048,"984c37",10)
    m.export()

    m = Prop("mine")
    for y, h, r, end, c in [(0,.018,.14,.156,IRON),(.018,.021,.156,.148,OLIVE),
                             (.039,.009,.148,.115,OLIVE),(.048,.005,.102,.102,GOLD),
                             (.053,.01,.095,.086,"676c47")]:
        m.tube(UP*y, UP*(y+h), r,end,c,16)
    for i in range(8):
        p = radial(i*tau/8)*.119
        m.tube(p+UP*.044,p+UP*.051,.009,.007,STEEL,6)
    m.export()


def barriers():
    m = Prop("barricade_concrete")
    for y, h, bottom, top, color in [(0,.19,.56,.55,DARK),(.19,.38,.55,.25,STONE),
                                      (.57,.77,.25,.21,"807e74"),(1.34,.06,.21,.15,CAP)]:
        m.hull([(s*1.4, y+j*h, t*depth/2) for j, depth in enumerate((bottom,top))
                for s,t in product(SIDES, repeat=2)], color)
    for s,t in product(SIDES,repeat=2):
        m.box("ca913a", s*1.06,1.08,t*.113, .16,.37,.018,roll=-.34)
    m.export()

    m = Prop("barricade_stone")
    for j in range(3):
        m.box((DARK,STONE,CAP)[j], 0,.22+j*.44,0, 1.21-j*.08,.44,1.21-j*.09,
              .065 if j == 2 else 0, yaw=(.01,-.08,.04)[j])
    m.export()

    m = Prop("sandbags")
    # Stagger the seams. Half sacks at the ends meet across the ring joins.
    for row in range(4):
        ends = [0, .5, 1.5, 2.5, 3.5, 4.5, 5.5, 6] if row%2 else range(7)
        for a,b in zip(ends,ends[1:]):
            x, y, z = (a+b)/2, .13+row*.232, m.rng.uniform(-.026,.026)
            points = []
            for t, bulge in [(-1,.52),(-.74,.94),(0,1),(.74,.94),(1,.52)]:
                for j in range(6):
                    angle = tau*j/6
                    points.append((x+t*(b-a)*.5, max(0,y+.151*bulge*sin(angle)+m.rng.uniform(-.01,.01)),
                                   z+.425*bulge*cos(angle)+t*.022))
            m.hull(points, m.rng.choice(["917d57","aa9368","847654","9c8961"]))
    m.export()


def bunker():
    m = Prop("bunker")
    box = m.box
    # Slab joints give the terrain sampler a roof vertex at least every 3 m
    # along the buried perimeter and a footing every 1.46 m on the apron.
    box(DARK, 0,4,0, 34,8,21)
    for i in range(12):
        x = (i-5.5)*35/12
        box(("73736a","696b63")[i%2], x,9.42,0, 35/12,3.16,26.76,.18)
    for s in SIDES:
        for i in range(10):
            box(STONE, s*16.8,9.23,(i-4.5)*2.65, 1.4,2.95,2.65,.12)
        for i in range(12):
            box(DARK, s*(i+.5)*35/24,.38,11.8, 35/24,.76,3,.06)
        for i in range(5):
            x = s*(3.25+i*3)
            box(("68675e","767469","65665f")[i%3], x,2.9,11.64, 3,4.4,2.62,.12)
            box("8b877a", x,7.27,11.8, 3,1.34,2.84,.09)
            box(BLACK, x,5.85,10.58, 3,1.55,.21)
            if i != 2:
                box(STONE, x,5.84,11.43, 3,1.57,2.26,.08)
            for y in (1.45,4.45,7.1):
                for dx in (-.96,.96):
                    m.tube([x+dx,y,12.92],[x+dx,y,13.24 if y>6 else 12.98],.087,.071,IRON,6)
        for x in (2.27, 5.94, 10.55, 15.97):
            box("565951", s*x,4.26,11.83, 1.01,7.12,3.02,.16)
        box("44493f", s*.85,3.24,10.72, 1.67,5,.43,.09)
        for y in (1.6,4.7):
            box(IRON, s*.86,y,11, 1.62,.22,.21)
        box(GOLD, s*2.28,3.5,13.33, .77,.42,.04)
    box(DARK, 0,6.83,11.74, 3.64,2.25,2.61,.12)
    box(BLACK, 0,4.12,10.96, 1.38,.55,.09)
    box(STEEL, 0,4.51,11.04, 1.62,.16,.29)
    m.export()


def stone(m):
    return m.rng.choice(["726e68","686560","7e776c","756f65","837b6f"])


def tower():
    m = Prop("castle_tower")
    # Sixteen flat faces, with wall-walk doors centred on the diagonals.
    for j in range(6):
        for i in range(16):
            radius = (3.77 if j == 0 else 3.54) - m.rng.uniform(0,.026)
            m.hull([radial((i+s*.5)*tau/16)*r + UP*(j*1.78+y)
                    for s in SIDES for r in (3.21,radius) for y in (0,1.78)], stone(m))
    m.tube(UP*10.64, UP*11.38, 3.49,4.4,DARK,16)
    m.tube(UP*11.38, UP*11.8, 4.4,4.34,CAP,16)
    for i in range(12):
        a = i*tau/12
        x, _, z = radial(a)*3.76
        m.box(stone(m), x,12.4,z, .86,1.2,1.23,.085,yaw=a)
    m.surface("castle_FrontBastions")
    for i in range(8):
        a = i*tau/8
        x, _, z = radial(a)*3.49
        m.box(BLACK, x,5.75,z, .09,1.22,.25,yaw=a)
    m.surface("castle_MetalDoor")
    m.export()


def masonry(m, x, z, width, depth, rows, step, blocks, base=0):
    """Hollow courses with alternating half blocks around a rectangular footprint."""
    for j in range(rows):
        ends = np.linspace(-.5,.5,blocks+1)
        if j%2:
            ends = np.r_[-.5,ends[:-1]+.5/blocks,.5]
        for s in SIDES:
            for a,b in zip(ends,ends[1:]):
                y = base+(j+.5)*step
                thick = m.rng.uniform(.51,.58)
                m.box(stone(m), x+(a+b)*width/2,y,z+s*(depth/2-.27),
                      (b-a)*width,step,thick)
                m.box(stone(m), x+s*(width/2-.27),y,z+(a+b)*(depth-1.08)/2,
                      thick,step,(b-a)*(depth-1.08))


def crown(m, x, z, w, d, y, n):
    m.box(DARK, x,y-.21,z, w-.24,.54,d-.24,.12)
    m.box(CAP, x,y+.15,z, w,.36,d,.07)
    for s in SIDES:
        for i in range(n):
            t = i/(n-1)-.5
            m.box(stone(m), x+t*(w-1.24),y+.92,z+s*(d/2-.52), 1.18,1.2,.89,.075)
            if 0 < i < n-1:
                m.box(stone(m), x+s*(w/2-.52),y+.92,z+t*(d-1.24), .89,1.2,1.18,.075)


def portal(m, z, radius, spring):
    # A segmented arch around paired timber leaves. The gate faces the torches.
    for j in range(13):
        outer = radius+(.72 if j == 6 else .52)
        m.hull([(r*cos(a),spring+r*sin(a),z+dz)
                for a in (tau*j/26,tau*(j+1)/26) for r in (radius,outer)
                for dz in (-.31,.27)], CAP if j%2==0 else STONE)
    for s in SIDES:
        for j in range(5):
            m.box(stone(m), s*(radius+.26),(j+.5)*spring/5,z, .52,spring/5,.58,.035)
    m.surface("castle_Front_Rampart")
    for s in SIDES:
        for j in range(6):
            x = (j+.5)*radius/6
            h = spring+(radius**2-x*x)**.5
            m.box((WOOD,OAK)[j%2], s*x,h/2,z-.18, radius/6,h,.29,.018)
    m.surface("castle_WoodDoor")
    for s in SIDES:
        for y in (.22*spring,.79*spring,1.1*spring):
            m.box(IRON, s*radius*.5,y,z, radius*.97,.17,.13)
            for t in (.15,.45,.83):
                m.tube([s*t*radius,y,z+.05],[s*t*radius,y,z+.1],.047,.04,STEEL,6)
        m.box(GOLD, s*.25,spring*.56,z, .21,.34,.15,.035)


def keep():
    m = Prop("castle_keep")
    masonry(m, 0,0,10.32,10.32,11,1.02,6)
    masonry(m, 0,-6.18,3.63,2.54,8,1.04,2)
    m.box(CAP, 0,8.48,-6.18, 4.1,.48,3.24,.11)
    for y in (.52, 5.66, 10.98):
        for s in SIDES:
            m.box(DARK, 0,y,s*5.04, 10.7,.45,.62,.08)
            m.box(DARK, s*5.04,y,0, .62,.45,9.46,.08)
    crown(m, 0,0,11.34,11.24,11.38,6)
    # Upper watch chamber starts above the lower roof.
    masonry(m, 0,0,5.8,5.8,3,1,3,base=11.7)
    crown(m, 0,0,6.61,6.61,14.67,4)
    for s,t in product(SIDES,repeat=2):
        m.box(STONE, s*4.85,5.54,t*4.85, 1.31,11.08,1.31,.12)
    portal(m, 5.35,1.18,2.57)
    for s in SIDES:
        for y in (4.72,8.22):
            for x in (-3.21,0,3.21):
                if x or y>6:
                    m.box(BLACK, x,y,s*5.18, .52,1.36,.1)
                m.box(BLACK, s*5.18,y,x, .1,1.36,.52)
        m.box(BLACK, 0,13.3,s*2.91, .61,1.02,.12)
    m.surface("castle_MetalDoor")
    m.export()


def gate():
    m = Prop("castle_gate")
    masonry(m, 0,.92,12.06,7.48,9,1,6)
    crown(m, 0,.92,12.95,8.3,9.03,7)
    for s in SIDES:
        x = s*4.57
        masonry(m, x,4.89,3.25,2.68,10,1,2)
        crown(m, x,4.89,3.82,3.06,10.16,2)
        for y in (.51,3.71,7.86):
            m.box(CAP, x,y,4.89, 3.55,.32,2.94,.07)
    m.box(DARK, 0,7.61,4.93, 6,.45,1.28,.09)
    portal(m, 5.04,2.07,3.38)
    for s in SIDES:
        for y in (2.25,5.89,8.9):
            m.box(BLACK, s*4.57,y,6.24, .33,1.3,.14)
        m.box(BLACK, s*3.1,6.6,-2.83, .43,1.56,.12)
    m.surface("castle_MetalDoor")
    m.export()


if __name__ == "__main__":
    supplies()
    equipment()
    barriers()
    bunker()
    tower()
    keep()
    gate()
