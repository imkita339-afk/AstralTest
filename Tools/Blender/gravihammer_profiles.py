"""Authoring guides in pixels of the approved 1536 x 1024 concept sheet.

Each station runs from the inner contour to the outer contour of a cheek.
Blade stations also specify the end of the metal cutting bevel. Coordinates
are converted to metric positions before casting the front, back and sides.
"""

import numpy as np


FRAMES = {
    "slate": ((273, 147), .0077, .20),
    "opal": ((782, 243), .00715, 0),
    "wine": ((274, 619), .00755, .22),
    "violet": ((754, 645), .0074, .22),
}

BLADE_RECTS = {"wine": (307, 521, 445, 741), "violet": (686, 523, 967, 666)}

# End facets of the hammer fit into their own steel shoes.
SLATE = [
    ((310, 199), (304, 91)), ((321, 198), (316, 89)),
    ((346, 194), (341, 85)), ((374, 190), (370, 81)),
    ((399, 187), (395, 78)),
]
# Visible stone plane, inset from the overhanging top and bottom facets.
SLATE_PAINT = [
    ((342, 185), (337, 110)), ((346, 184), (341, 110)),
    ((362, 182), (357, 108)), ((383, 179), (378, 104)),
    ((398, 177), (394, 101)),
]
SLATE_LEFT_PAINT = [
    ((223,185),(217,121)), ((213,189),(206,124)), ((194,193),(188,127)),
    ((172,198),(167,131)), ((152,202),(149,135)),
]

# All three thrown stages use the same bowed, flared wing casting.
WING = [
    ((813, 275), (815, 225)), ((838, 260), (839, 212)),
    ((857, 249), (857, 190)), ((871, 235), (875, 172)),
    ((892, 219), (897, 154)), ((913, 209), (906, 145)),
    ((939, 201), (917, 121)), ((972, 195), (949, 104)),
]
OPAL_PAINT = [
    ((842, 251), (843, 219)), ((847, 250), (849, 211)),
    ((859, 244), (862, 192)), ((872, 232), (881, 174)),
    ((893, 216), (899, 157)), ((913, 206), (910, 147)),
    ((940, 197), (920, 124)), ((971, 191), (948, 107)),
]
EMBER_PAINT = [
    ((1331, 257), (1332, 222)), ((1339, 250), (1340, 213)),
    ((1350, 245), (1355, 194)), ((1366, 230), (1375, 175)),
    ((1387, 218), (1394, 160)), ((1411, 205), (1399, 149)),
    ((1436, 199), (1407, 128)), ((1466, 191), (1438, 110)),
]
CRYSTAL_PAINT = [
    ((1332, 678), (1335, 643)), ((1344, 671), (1342, 631)),
    ((1359, 660), (1355, 612)), ((1374, 647), (1367, 597)),
    ((1389, 634), (1384, 586)), ((1400, 628), (1383, 579)),
    ((1422, 621), (1388, 554)), ((1440, 612), (1416, 535)),
]

# Inner hook, start of the warm bevel, sharpened outer silhouette.
AXE = [
    ((399, 527), (401, 526), (402, 524)),
    ((356, 536), (405, 540), (413, 537)),
    ((354, 547), (413, 555), (424, 553)),
    ((348, 562), (421, 579), (435, 578)),
    ((331, 578), (426, 603), (440, 604)),
    ((311, 584), (427, 623), (442, 624)),
    ((314, 617), (426, 642), (441, 644)),
    ((320, 662), (424, 658), (438, 662)),
    ((337, 648), (421, 673), (434, 680)),
    ((353, 644), (418, 686), (428, 696)),
    ((373, 650), (413, 704), (420, 713)),
    ((388, 665), (409, 718), (412, 726)),
    ((398, 687), (405, 731), (406, 735)),
    ((401, 713), (403, 736), (404, 738)),
    ((402, 734), (402.6, 737), (403, 739)),
]

# The two horns of one comma meet at the hub. The second casting is rotated
# by half a turn, including its UVs and its edge, around the levitating core.
SPIN = [
    ((697, 560), (695, 560), (690, 563)),
    ((729, 555), (721, 550), (717, 549)),
    ((758, 557), (751, 544), (748, 538)),
    ((784, 565), (784, 539), (781, 532)),
    ((798, 577), (813, 537), (813, 527)),
    ((799, 589), (842, 540), (844, 528)),
    ((789, 604), (869, 548), (875, 533)),
    ((773, 615), (894, 559), (904, 545)),
    ((780, 639), (915, 575), (928, 562)),
    ((810, 660), (933, 595), (948, 585)),
    ((825, 646), (943, 612), (958, 610)),
    ((852, 630), (952, 628), (963, 630)),
    ((885, 621), (958, 640), (964, 642)),
    ((914, 621), (961, 647), (964, 649)),
    ((944, 633), (962, 649), (963.5, 651)),
    ((960, 648), (963, 651), (963.5, 652)),
]


def contours(stations, s, smooth=True):
    table = np.asarray(stations, dtype=float)
    position = np.clip(s, 0, 1) * (len(table) - 1)
    i = np.minimum(position.astype(int), len(table) - 2)
    weight = (position - i)[..., None, None]
    a, b = table[i], table[i + 1]
    if not smooth:
        return a + (b - a) * weight
    before, after = table[np.maximum(0, i - 1)], table[np.minimum(len(table) - 1, i + 2)]
    # Local tangent limiting keeps narrow horn tips and hooked shoulders intact.
    limit = np.abs(b - a) * 2
    ma = np.clip((b - before) * .5, -limit, limit)
    mb = np.clip((after - a) * .5, -limit, limit)
    return (a + weight * (ma + weight * (3 * (b-a) - 2*ma - mb
                                          + weight * (2*(a-b) + ma + mb))))


def wing_bow(s, t):
    corner = np.interp(t, (0,.37,.68,1), (0,.92,.72,0))
    return 20 * np.maximum(0, (s - .66) / .34) ** 1.4 * corner


def painted_xy(stations, s, t, wing=False):
    curves = contours(stations, s)
    point = curves[..., 0, :] * (1-t[..., None]) + curves[..., 1, :] * t[..., None]
    if wing:
        point[..., 0] += wing_bow(s, t)
    return point


def local_point(frame, point):
    (cx, cy), scale, angle = FRAMES[frame]
    x, z = (point[0]-cx)*scale, (cy-point[1])*scale
    co, si = np.cos(angle), np.sin(angle)
    return (x*co+z*si, z*co-x*si)
