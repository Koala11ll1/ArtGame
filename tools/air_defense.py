"""Run from the repo root. Forward is +Y here, -Z in Godot."""
from low_poly import (box, post, front, tube, bar, sides, part, save,
                      M, D, G, S, K, T, R, I, N, pi, sin, cos)


def mount(level):
    if level == 1:
        for i in range(3):
            a = 2*pi*i/3
            x, y = sin(a), cos(a)
            tube(M, (x, y, .08), (0, 0, .85), .075)
            post(D, x, y, 0, .1, .17)
        post(D, 0, 0, .7, .39, .13)
    elif level == 2:
        box(M, 0, 0, .55, 1.8, 1.7, .32)
        for s in sides:
            bar(K, s*1.04-.15, 0, .5, .3, .5, n=16)
            bar(M, s*1.04-.17, 0, .5, .34, .32)
            bar(S, s*1.04-.19, 0, .5, .38, .14)
            tube(M, (s*.52, 0, .54), (0, -2, .15), .11)
            post(D, s*.55, .7, 0, .5, .095)
        post(D, 0, -2, 0, .14, .2, hole=.11)
    else:
        post(D, 0, 0, 0, .28, 1.65, n=16)
        post(M, 0, 0, .28, .53, 1.5, 1.18, n=16)
        for i in range(12):
            a = pi*i/6
            post(S, 1.54*sin(a), 1.54*cos(a), .28, .06, .06, n=6)
    if level > 1:
        post(D, 0, 0, .7, .38, .81)
    part("Mount")


def turret(level, height):
    post(M, 0, 0, 1.07, .16, .3*level)
    for s in sides:
        x = s*(.25*level+.08)
        box(M, x, 0, (1.15+height)/2, .16, .49, height-.95)
        bar(T, x-.13, 0, height, .26, .17)
        if level == 2:
            box(M, s*.86, .28, 1.74, .55, .12, 1.25, b=s*.12)
            box(I, s*.86, .355, 1.98, .42, .04, .08)
    if level >= 3:
        # Offset the scanner clear of the elevating breech.
        post(D, 1.44, -.45, 1.16, height-.28, .105)
        box(M, 1.14, -.34, 1.4, .94, .64, .48)
        if level == 3:
            front(T, 1.44, -.58, height+.83, .31, .19, .67, n=16)
            front(D, 1.44, -.27, height+.83, .065, .62)
            front(S, 1.44, -.25, height+.83, .42, .055)
        else:
            box(M, 1.44, -.43, height+.88, 1.62, .28, 1.06, a=.2)
            for i in range(6):
                box(D, 1.44, -.34-i*.03, height+.51+i*.15, 1.46, .11, .11, a=.2)
            post(R, 2, -.43, height+1.41, .15, .08)
    part("Turret")


def barrels(level):
    # Local origin is the trunnion.
    if level == 4:
        for s in sides:
            for z in (-.26, .26):
                x = .48*s
                box(M, x, .85, z, .85, 2.8, .51)
                for y in (-.42, 1.94):
                    box(T, x, y, z, .89, .14, .55)
                front(D, x, 2.25, z, .09, .246)
                front(I, x, 2.34, z, .2, .177)
                front(R, x, 2.54, z, .39, .18, .018)
    elif level == 3:
        front(M, 0, -.54, 0, 1.18, .54)
        for i in range(6):
            a = i*pi/3
            front(D, .285*sin(a), .63, .285*cos(a), 2.14, .105, hole=.06)
        for y in (.78, 1.72, 2.49):
            front(S, 0, y, 0, .13, .43)
    else:
        for s in sides:
            x = .155*s*level
            box(D, x, .13, 0, .21*level, .97, .24*level)
            box(T, x, .07, .15*level, .19*level, .42, .09*level)
            front(S, x, .58, 0, .44, .083*level)
            front(D, x, 1, 0, .67*level, .062*level)
            front(N, x, .88+.67*level, 0, .21, .09*level, hole=.05*level)
            for i in range(5):
                front(G, x, -.28+i*.1, .12*level, .035, .043)
    part("Barrels")


for level in range(1, 5):
    mount(level)
    turret(level, 1.2+.34*level)
    barrels(level)
    save(f"ad_{level}")
