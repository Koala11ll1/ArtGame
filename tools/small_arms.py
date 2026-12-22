"""Run from repo root. Grip at origin, muzzle forward. Separate moving parts."""
from low_poly import box, front, bar, part, save, D, K, S, W, M, T, G


def weapon(name, trim, length, pistol=False, heavy=False):
    box(K, 0, 0, 0, .068, .084, .17, a=-.18)
    box(trim, 0, 0, -.01, .074, .063, .113, a=-.18)
    box(D, 0, .062, .008, .035, .091, .014, r=0)
    box(D, 0, .101, .031, .035, .014, .06, r=0)
    box(G, 0, .052, .041, .014, .012, .038, a=.35)
    if pistol:
        box(D, 0, .068, .068, .07, .225, .047)
        front(K, 0, .12, .102, length-.12, .023, hole=.014)
        if trim == T:
            front(D, 0, .21, .102, .129, .034, hole=.016)
    else:
        box(D, 0, .071, .095, .09, .324, .114)
        box(trim, 0, .32, .091, .087, .22, .098)
        for i in range(6):
            box(K, 0, .25+i*.029, .11, .09, .015, .023, r=0)
        front(D, 0, .42, .103, length-.42, .022, n=8)
        front(K, 0, length-.05, .103, .077, .033, hole=.016)
        front(D, 0, -.29, .094, .22, .028, n=8)
        box(trim, 0, -.218, .076, .075, .162, .086 if trim == M else .119)
        box(K, 0, -.301, .063, .08, .027, .152)
        box(D, 0, .415, .153, .022, .025, .078)
        if trim != W:
            box(K, 0, .034, .16, .055, .136, .035)
            front(D, 0, -.04, .202, .154, .043, hole=.032)
            front(G, 0, .089, .202, .004, .031)
        else:
            box(K, 0, -.041, .16, .055, .04, .03)
        if heavy:
            for x in (-.058, .058):
                front(K, x, .39, .061, .199, .014)
                box(D, x, .59, .061, .043, .033, .045)
    part('Frame')
    if pistol:
        box(K, 0, -.015, -.093, .074, .082, .026)
        box(S, 0, 0, -.018, .046, .05, .126, a=-.18)
    elif heavy:
        box(M, 0, .151, -.049, .184, .155, .209)
        box(K, 0, .151, -.124, .19, .16, .026)
    else:
        box(K, 0, .143, -.009, .063, .093, .124, a=.14)
        box(D, 0, .168, -.11, .062, .091, .116, a=.36)
        box(K, 0, .188, -.164, .068, .099, .021, a=.36)
    part('Magazine')
    if pistol:
        box(trim, 0, length/2-.055, .107, .077, length+.025, .062)
        for y in (-.035, length-.093):
            box(K, 0, y, .143, .024, .023, .017)
        for i in range(4):
            box(D, 0, -.041+i*.012, .105, .08, .006, .042, r=0)
    else:
        bar(S, -.089, .097, .112, .14, .014, n=6)
        box(K, -.083, .097, .112, .028, .048, .032)
    part('Bolt')
    save(name, gun=True)


weapon('Alder', W, .602)
weapon('Kite', M, .49)
weapon('Badger', T, .71, heavy=True)
weapon('Finch', S, .228, pistol=True)
weapon('Dusk', T, .265, pistol=True)
