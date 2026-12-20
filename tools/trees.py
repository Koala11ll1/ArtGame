"""Run python tools/trees.py to rebuild the shared bark and seven trees."""
import numpy as np
from map_glb import Model, UP, radial
from textures.tree_textures import generate

BARK = "73503a"


def conifer(seed, name, budget, height, width, base, layers):
    m = Model(seed)
    wind = name == "pine_wind"
    alpine = name == "fir_alpine"
    lean = radial(0) * (.13 if wind else .017)
    axis = UP + lean
    m.tube(UP*0, axis*height*.94, .38, .085, BARK, 5, True)
    for k, size in enumerate(layers):
        t = k / len(layers)
        root = axis * (base + (height-base)*t)
        for i in range(size):
            angle = i*2*np.pi/size + k*1.72 + m.rng.uniform(-.17,.17)
            d, side = radial(angle), radial(angle+np.pi/2)
            radius = width*(1-.66*t)*m.rng.uniform(.83,1.12)
            if wind:
                radius *= .87+.53*d[0]
            tip = root + d*radius - UP*m.rng.uniform(.28,.91)
            inner = root - UP*.32
            spread = side*radius*.58
            peak = root + d*.18 + UP*(height-base)/len(layers)*1.48
            m.hull([inner-spread, inner+spread, tip, peak],
                   ("648078" if i%3 == 0 else "435e56") if alpine else
                   ("435d39" if "pine" in name else "34523e"))
    m.save(name, budget, True, height)


def bare(dry):
    m = Model(113+dry)

    def limb(a, b, r, end, n=4):
        m.tube(a, b, r, end, "886343" if dry else "796453", n, True, "b78c5c")

    fork = (.42, 2.45 if dry else 4, .18)
    limb((0,0,0), fork, .4, .28, 6)
    if dry:
        for i in range(3):
            d = radial(2.1*i)
            joint = fork + 1.65*d + UP*(1.3+.38*i)
            limb(fork, joint, .21, .14)
            limb(joint, joint+d*1.45+UP*.85, .14, .045)
            limb(joint, joint+radial(2.1*i+1)*.86+UP*1.54, .12, .035)
    else:
        limb(fork, (-.1,7,.2), .29,.18,5)
        for s in [-1,1]:
            limb((-.1,6.91,.2), (.42*s,8.55+.45*s,.1*s), .135,.024)
            limb(fork, (2*s,5.75+.48*s,s), .15,.045)
        limb((.08,6,.2), (.7,7,-1.42), .12,.03)
    m.save("acacia_dry" if dry else "snag_split", 132 if dry else 96, True, 6 if dry else 9)


if __name__ == "__main__":
    generate()
    conifer(1,"pine_tall",116,15,3.15,5,[6,6,5,4,4])
    conifer(2,"pine_wide",96,11,3.95,3.3,[6,6,5,3])
    conifer(3,"fir_dense",108,12,3.3,1.3,[6,5,5,4,3])
    conifer(4,"pine_wind",88,9,2.65,2.8,[5,5,4,4])
    conifer(5,"fir_alpine",108,12,2.36,1.6,[6,5,5,4,3])
    bare(False)
    bare(True)
