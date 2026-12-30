"""Tworzy modele low poly (auto, koło, budynki) w Blenderze i eksportuje je do FBX.

Uruchomienie: otwórz modele.blend, zakładka Scripting > Open > ten plik > Run Script.
Uwaga: skrypt buduje wszystko od nowa i nadpisuje modele.blend oraz pliki FBX.
Przód każdego modelu patrzy w stronę -Y w Blenderze, czyli +Z w Unity.
"""
import math
import os

import bpy  # musi być przed bmesh, gdy skrypt działa poza Blenderem
import bmesh
from mathutils import Matrix, Vector

HERE = os.path.dirname(os.path.abspath(bpy.data.filepath or __file__))
MODELS = os.path.join(os.path.dirname(HERE), "Assets", "Models")

COLORS = {  # nazwy muszą się zgadzać z paletą w CityBuilder.cs
    "Lakier": (.82, .16, .12), "Szyba": (.12, .18, .24), "Ciemny": (.14, .15, .18), "Metal": (.55, .57, .6),
    "Guma": (.07, .07, .07), "Swiatlo": (1, .96, .8), "Swiatlo tylne": (.55, .03, .03), "Linie": (.92, .92, .88),
    "Sciana": (.93, .82, .62), "Rama": (.95, .95, .93), "Okno": (.32, .5, .62), "Dachowka": (.66, .29, .2),
    "Dach": (.32, .3, .3), "Markiza": (.15, .5, .48), "Beton": (.68, .67, .64), "Drewno": (.42, .28, .17),
    "Cegla": (.62, .32, .25),
}


def material(name):
    m = bpy.data.materials.get(name)
    if m is None:
        m = bpy.data.materials.new(name)
        m.use_nodes = True
        # kolory palety są w sRGB, Blender liczy liniowo
        rgb = [c ** 2.2 for c in COLORS[name]]
        bsdf = next(n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
        bsdf.inputs["Base Color"].default_value = (*rgb, 1)
        bsdf.inputs["Roughness"].default_value = .25 if name in ("Szyba", "Okno", "Lakier") else .85
        m.diffuse_color = (*rgb, 1)
    return m


class Model:
    """Jedna siatka składana z prostych brył, z wieloma materiałami."""

    def __init__(self, name):
        self.name, self.bm, self.mats = name, bmesh.new(), []

    def slot(self, mat):
        if mat not in self.mats:
            self.mats.append(mat)
        return self.mats.index(mat)

    def hull(self, bottom, top, mat):
        """Bryła z dwóch wielokątów o tej samej liczbie punktów."""
        a = [self.bm.verts.new(p) for p in bottom]
        b = [self.bm.verts.new(p) for p in top]
        n = len(a)
        faces = [self.bm.faces.new(a[::-1]), self.bm.faces.new(b)]
        faces += [self.bm.faces.new((a[i], a[(i + 1) % n], b[(i + 1) % n], b[i])) for i in range(n)]
        for f in faces:
            f.material_index = self.slot(mat)
        bmesh.ops.recalc_face_normals(self.bm, faces=faces)
        return faces

    def box(self, center, size, mat):
        (x, y, z), (w, d, h) = center, (s / 2 for s in size)
        ring = [(x - w, y - d), (x + w, y - d), (x + w, y + d), (x - w, y + d)]
        return self.hull([(*p, z - h) for p in ring], [(*p, z + h) for p in ring], mat)

    def gable(self, w, d, z, h, mat, wall, over=.5):
        """Dach dwuspadowy z kalenicą wzdłuż X oraz ściany szczytowe."""
        for s in (-1, 1):
            self.hull([(s * w / 2, -d / 2, z), (s * w / 2, d / 2, z), (s * w / 2, 0, z + h)],
                      [(s * (w / 2 - .2), -d / 2, z), (s * (w / 2 - .2), d / 2, z), (s * (w / 2 - .2), 0, z + h)], wall)
            x, y = w / 2 + over, d / 2 + over
            drop = h * over / (d / 2)
            low = [(-x, s * y, z - drop), (x, s * y, z - drop), (x, 0, z + h), (-x, 0, z + h)]
            self.hull(low, [(a, b, c + .28) for a, b, c in low], mat)

    def facade(self, side, w, d):
        """Zwraca funkcję (wzdłuż ściany, wysokość, odsunięcie) -> bryła na danej elewacji."""
        ang = {"front": 0, "right": 90, "back": 180, "left": 270}[side]
        dist = (d if side in ("front", "back") else w) / 2
        rot = Matrix.Rotation(math.radians(ang), 4, "Z")

        def put(u, z, out, size, mat):
            before = set(self.bm.verts)
            self.box((u, -dist - out, z), size, mat)
            bmesh.ops.transform(self.bm, matrix=rot, verts=[v for v in self.bm.verts if v not in before])
        return put

    def window(self, put, u, z, w=1.4, h=1.6, mullion=True):
        put(u, z, .02, (w, .08, h), "Okno")
        for s in (-1, 1):
            put(u + s * w / 2, z, .07, (.12, .2, h + .12), "Rama")
        put(u, z + h / 2, .07, (w, .2, .12), "Rama")
        put(u, z - h / 2 - .04, .13, (w + .35, .34, .1), "Beton")
        if mullion:
            put(u, z, .05, (.07, .12, h), "Rama")

    def door(self, put, u, w=1.3, h=2.3, mat="Drewno"):
        put(u, h / 2, .05, (w, .14, h), mat)
        for s in (-1, 1):
            put(u + s * (w / 2 + .06), h / 2, .1, (.14, .26, h), "Rama")
        put(u, h + .07, .1, (w + .26, .26, .14), "Rama")
        put(u + w * .33, h * .45, .15, (.08, .1, .2), "Metal")
        put(u, .08, .5, (w + .8, 1.0, .16), "Beton")

    def awning(self, put_side, u, z, w, d_front, depth=1.3, mat="Markiza"):
        """Skośna markiza w paski, tylko na froncie."""
        n = max(4, int(w / .7))
        for i in range(n):
            a, b = u - w / 2 + w * i / n, u - w / 2 + w * (i + 1) / n
            y0, y1 = -d_front / 2, -d_front / 2 - depth
            low = [(a, y1, z - .5), (b, y1, z - .5), (b, y0, z), (a, y0, z)]
            self.hull(low, [(p, q, r + .1) for p, q, r in low], mat if i % 2 == 0 else "Rama")

    def finish(self, bevel=0):
        mesh = bpy.data.meshes.new(self.name)
        if bevel:
            edges = [e for e in self.bm.edges if len(e.link_faces) == 2 and e.calc_face_angle(0) > .5]
            bmesh.ops.bevel(self.bm, geom=edges, offset=bevel, segments=1, affect="EDGES", clamp_overlap=True)
        bmesh.ops.triangulate(self.bm, faces=self.bm.faces[:])
        self.bm.to_mesh(mesh)
        self.bm.free()
        for m in self.mats:
            mesh.materials.append(material(m))
        obj = bpy.data.objects.new(self.name, mesh)
        bpy.context.collection.objects.link(obj)
        return obj


# ------------------------------------------------------------------ Samochód

def car():
    # Najpierw karoseria z fazowanymi krawędziami. Profil boczny: (do przodu, wysokość).
    def arch(c, r=.44):
        return [(c - r * math.cos(t), .35 + r * math.sin(t)) for t in [math.pi * i / 6 for i in range(7)]]
    outline = ([(-2.0, .28)] + [(-1.74, .28)] + arch(-1.3) + [(-.86, .28), (.86, .28)] + arch(1.3) + [(1.74, .28), (2.0, .28)]
               + [(2.1, .45), (2.1, .68), (1.95, .82), (.95, .95), (-1.95, .97), (-2.1, .86), (-2.1, .45)])
    b = Model("Nadwozie")
    b.hull([(-.9, -u, z) for u, z in outline], [(.9, -u, z) for u, z in outline], "Lakier")
    body = b.finish(bevel=.045)

    m = Model("Kabina i detale")
    m.box((0, 0, .5), (1.2, 3.9, .42), "Ciemny")  # wnętrze nadkoli i podwozie

    # Kabina z trzech pierścieni; okna to wciśnięte ściany.
    def ring(front, z, half, rear):
        return [(-half, -front, z), (half, -front, z), (half, -rear, z), (-half, -rear, z)]
    base, top = (.95, -.5, -1.92), (.2, -.55, -1.6)
    for i in range(2):
        faces = m.hull(ring(base[i], .94, .83, base[i + 1]), ring(top[i], 1.43, .67, top[i + 1]), "Lakier")
        for f in faces:
            c, n = f.calc_center_median(), f.normal
            outside = abs(n.x) > .5 or (i == 0 and n.y < -.3) or (i == 1 and n.y > .3)
            if outside and abs(n.z) < .9 and c.z > 1:
                bmesh.ops.inset_region(m.bm, faces=[f], thickness=.055, depth=-.02)
                f.material_index = m.slot("Szyba")
    m.box((0, .68, 1.45), (1.3, 1.75, .07), "Lakier")

    m.box((0, -2.1, .42), (1.72, .16, .2), "Ciemny")
    m.box((0, 2.1, .42), (1.72, .16, .2), "Ciemny")
    m.box((0, -2.1, .62), (.8, .06, .13), "Ciemny")
    m.box((0, -2.19, .42), (.5, .03, .11), "Linie")
    m.box((0, 2.11, .66), (.5, .04, .11), "Linie")
    for s in (-1, 1):
        m.box((s * .66, -2.09, .63), (.34, .08, .17), "Swiatlo")
        m.box((s * .7, 2.09, .74), (.26, .06, .2), "Swiatlo tylne")
        m.box((s * .97, -.62, 1.02), (.2, .12, .14), "Lakier")       # lusterka
        m.box((s * .97, -.55, 1.02), (.15, .03, .1), "Szyba")
        for y in (-.78, .52):                                          # szczeliny drzwi
            m.box((s * .899, y, .7), (.012, .02, .4), "Ciemny")
        for y in (.3, 1.0 - .22):
            m.box((s * .905, y - (.0 if y < .5 else -.0), .84), (.03, .17, .035), "Metal")
        m.box((s * .89, 0, .31), (.06, 1.7, .08), "Ciemny")          # progi
    m.box((.45, 2.12, .3), (.09, .16, .09), "Metal")
    details = m.finish()

    # Łączymy w jeden obiekt.
    bpy.ops.object.select_all(action="DESELECT")
    for o in (body, details):
        o.select_set(True)
    bpy.context.view_layer.objects.active = body
    bpy.ops.object.join()
    body.name = body.data.name = "Samochod"
    return body


def wheel():
    m = Model("Kolo")
    def disc(r, x0, x1, n, mat):
        ring = [(r * math.cos(2 * math.pi * i / n), r * math.sin(2 * math.pi * i / n)) for i in range(n)]
        m.hull([(x0, *p) for p in ring], [(x1, *p) for p in ring], mat)
    disc(.35, -.1, .1, 14, "Guma")
    disc(.31, -.125, .125, 14, "Guma")
    disc(.22, -.135, .135, 10, "Metal")
    disc(.055, -.155, .155, 6, "Ciemny")
    for k in range(5):  # otwory w feldze
        t = 2 * math.pi * k / 5
        m.box((0, .14 * math.cos(t), .14 * math.sin(t)), (.276, .06, .06), "Ciemny")
    return m.finish()


# ------------------------------------------------------------------ Budynki

SIDES = ("front", "right", "back", "left")


def townhouse():
    """Kamienica ze sklepem na parterze i spadzistym dachem."""
    m, w, d = Model("Kamienica"), 13, 12
    m.box((0, 0, 1.75), (w, d, 3.5), "Beton")
    m.box((0, 0, 8), (w, d, 9), "Sciana")
    for z in (3.5, 6.5, 9.5):
        m.box((0, 0, z), (w + .3, d + .3, .22), "Rama")
    m.box((0, 0, 12.5), (w + .7, d + .7, .4), "Rama")
    m.gable(w, d, 12.6, 4.2, "Dachowka", "Sciana", .55)
    for side in SIDES:
        put, span = m.facade(side, w, d), w if side in ("front", "back") else d
        for k in range(3):
            for u in (-4.2, -1.4, 1.4, 4.2):
                m.window(put, u, 5.1 + 3 * k)
        if side == "front":
            for u in (-3.9, 3.9):
                m.window(put, u, 1.65, 3.6, 2.1)
            m.door(put, 0, 1.5, 2.4)
            for s in (-1, 1):
                m.awning(None, s * 3.9, 3.35, 4.2, d)
        else:
            for u in (-4.2, 0, 4.2):
                m.window(put, u, 1.9, 1.4, 1.3)
    front = m.facade("front", w, d)
    for u in (-2.8, 2.8):  # lukarny
        m.box((u, -3.9, 14.3), (1.9, 2.6, 1.9), "Sciana")
        m.box((u, -4.0, 15.35), (2.3, 3.0, .22), "Dachowka")
        m.box((u, -5.22, 14.35), (1.15, .08, 1.15), "Okno")
        for s in (-1, 1):
            m.box((u + s * .6, -5.25, 14.35), (.1, .14, 1.25), "Rama")
    m.box((4.4, 1.6, 16.6), (.9, .9, 2.6), "Cegla")
    m.box((4.4, 1.6, 17.95), (1.1, 1.1, .2), "Beton")
    return m.finish()


def apartments():
    """Blok z balkonami."""
    m, w, d, floors = Model("Blok"), 15, 11, 6
    h = 3 * floors + .6
    m.box((0, 0, h / 2), (w, d, h), "Sciana")
    m.box((0, 0, .5), (w + .16, d + .16, 1.0), "Beton")
    for s in (-1, 1):
        m.box((s * w / 2, 0, h / 2), (.5, d + .5, h + .02), "Beton")
        m.box((0, s * d / 2, h + .35), (w + .5, .3, .7), "Beton")
        m.box((s * w / 2, 0, h + .35), (.3, d - .3, .7), "Beton")
    m.box((0, 0, h + .05), (w, d, .12), "Dach")
    for side in SIDES:
        put = m.facade(side, w + (.5 if side in ("left", "right") else 0), d)
        us = (-5.4, -1.9, 1.9, 5.4) if side in ("front", "back") else (-2.8, 2.8)
        for k in range(floors):
            z = 2.1 + 3 * k
            for u in us:
                if side == "front" and k == 0 and abs(u) < 2:
                    continue
                m.window(put, u, z, 1.7, 1.5)
                if side in ("front", "back") and k > 0 and abs(u) > 5:
                    put(u, z - 1.25, .75, (3.0, 1.5, .18), "Beton")
                    put(u, z - .65, 1.45, (3.0, .1, .95), "Markiza")
                    for s in (-1, 1):
                        put(u + s * 1.45, z - .65, .75, (.1, 1.4, .95), "Markiza")
    put = m.facade("front", w, d)
    m.door(put, 0, 2.0, 2.4, "Szyba")
    put(0, 2.95, .9, (3.6, 1.8, .22), "Dach")
    m.box((3, 1.5, h + 1.2), (3.2, 3.2, 2.4), "Beton")
    m.box((3, 1.5, h + 2.45), (3.6, 3.6, .2), "Dach")
    m.box((-4, 0, h + .6), (1.6, 1.2, 1.0), "Metal")
    m.box((-4, 2.6, h + .6), (1.6, 1.2, 1.0), "Metal")
    return m.finish()


def house():
    """Dom jednorodzinny z gankiem i garażem."""
    m, w, d = Model("Dom"), 9.5, 9
    m.box((0, 0, 3), (w, d, 6), "Sciana")
    m.box((0, 0, .3), (w + .2, d + .2, .6), "Beton")
    m.gable(w, d, 6, 3.6, "Dachowka", "Sciana", .7)
    m.box((6.6, .8, 1.5), (3.8, 6.4, 3), "Sciana")
    m.box((6.6, .8, 3.1), (4.2, 6.9, .28), "Dach")
    m.box((6.6, -2.44, 1.2), (2.9, .12, 2.3), "Rama")
    for i in range(4):
        m.box((6.6, -2.51, .5 + .5 * i), (2.8, .06, .05), "Metal")
    for side in SIDES:
        put = m.facade(side, w, d)
        for k in range(2):
            for u in (-2.9, 0, 2.9):
                if (k == 0 and side == "front" and u == 0) or (k == 0 and side == "right"):
                    continue
                m.window(put, u, 1.95 + 2.7 * k, 1.3, 1.3)
    put = m.facade("front", w, d)
    m.door(put, 0)
    put(0, 2.95, .95, (3.2, 1.9, .2), "Dachowka")
    for s in (-1, 1):
        put(s * 1.4, 1.45, 1.7, (.18, .18, 2.9), "Rama")
    m.box((-2.6, 1.6, 9.0), (.9, .9, 2.4), "Cegla")
    m.box((-2.6, 1.6, 10.25), (1.1, 1.1, .16), "Beton")
    return m.finish()


def office():
    """Szklany biurowiec z cofniętą wieżą."""
    m = Model("Biurowiec")
    def block(w, d, z0, floors):
        h = 3.2 * floors
        m.box((0, 0, z0 + h / 2), (w - .5, d - .5, h), "Okno")
        for k in range(floors + 1):
            m.box((0, 0, z0 + 3.2 * k + .3), (w, d, .75), "Beton")
        for side in SIDES:
            put, span = m.facade(side, w - .5, d - .5), (w if side in ("front", "back") else d)
            n = int(span / 2.2)
            for i in range(n + 1):
                put(-span / 2 + .3 + (span - .6) * i / n, z0 + h / 2, .06, (.2, .3, h - .3), "Rama")
        m.box((0, 0, z0 + h + .75), (w + .3, d + .3, .18), "Dach")
        return z0 + h + .8
    z = block(15, 14, 0, 3)
    z = block(11, 10, z - .3, 5)
    put = m.facade("front", 15, 14)
    put(0, 1.35, .1, (3.4, .4, 2.7), "Szyba")
    put(0, 1.35, .33, (.08, .06, 2.6), "Metal")
    put(0, 2.95, .8, (5, 1.8, .25), "Markiza")
    m.box((-2, 1, z + .7), (3, 2.4, 1.5), "Metal")
    m.box((2.6, -1, z + .45), (1.6, 1.6, 1), "Beton")
    m.box((3.4, 2.6, z + 2.2), (.12, .12, 4.5), "Metal")
    return m.finish()


def shop():
    """Niski sklep z witrynami i szyldem."""
    m, w, d = Model("Sklep"), 14, 11
    m.box((0, 0, 2.2), (w, d, 4.4), "Cegla")
    m.box((0, 0, .25), (w + .2, d + .2, .5), "Beton")
    for s in (-1, 1):
        m.box((0, s * d / 2, 4.6), (w + .5, .5, .9), "Beton")
        m.box((s * w / 2, 0, 4.6), (.5, d - .5, .9), "Beton")
    m.box((0, 0, 4.42), (w, d, .1), "Dach")
    front = m.facade("front", w, d)
    for u in (-4.3, 4.3):
        m.window(front, u, 1.75, 4.2, 2.2)
        m.awning(None, u, 3.55, 4.8, d, 1.5)
    m.door(front, 0, 2.0, 2.5, "Szyba")
    front(0, 5.35, .3, (7, .3, 1.5), "Markiza")
    front(0, 5.35, .48, (5.6, .08, .35), "Rama")
    front(0, 5.0, .48, (3.6, .08, .16), "Rama")
    for side in ("left", "right", "back"):
        put = m.facade(side, w, d)
        for u in (-3.4, 0, 3.4):
            m.window(put, u, 2.5, 1.5, 1.1)
    for x in (-3.5, 0):
        m.box((x, 1.5, 5.0), (1.8, 1.4, 1.1), "Metal")
        m.box((x, 1.5, 5.58), (1.2, 1.0, .08), "Ciemny")
    m.box((4.6, 2, 5.2), (.6, .6, 1.6), "Metal")
    return m.finish()


def workshop():
    """Warsztat / magazyn z bramami i dachem pilastym."""
    m, w, d = Model("Warsztat"), 15, 13
    m.box((0, 0, 2.6), (w, d, 5.2), "Sciana")
    m.box((0, 0, .5), (w + .16, d + .16, 1), "Beton")
    n = 3
    for i in range(n):
        a, b = -w / 2 + w * i / n, -w / 2 + w * (i + 1) / n
        lo, hi = -d / 2 - .1, d / 2 + .1
        m.hull([(a, lo, 5.2), (b, lo, 5.2), (a, lo, 7.4)], [(a, hi, 5.2), (b, hi, 5.2), (a, hi, 7.4)], "Dach")
        m.box((a - .03, 0, 6.25), (.1, d - 1.2, 1.4), "Okno")
        for k in range(6):
            m.box((a - .06, -d / 2 + .6 + (d - 1.2) * k / 5, 6.25), (.14, .12, 1.5), "Rama")
    put = m.facade("front", w, d)
    for u in (-4.6, 0):
        put(u, 1.9, .05, (3.7, .2, 3.8), "Metal")
        for k in range(7):
            put(u, .5 + .5 * k, .17, (3.6, .06, .07), "Ciemny")
        for s in (-1, 1):
            put(u + s * 1.95, 1.95, .15, (.22, .34, 3.9), "Markiza")
        put(u, 3.95, .15, (4.1, .34, .25), "Markiza")
    m.door(put, 4.0, 1.2, 2.3, "Drewno")
    m.window(put, 6.0, 1.9, 1.2, 1.2)
    put(4.9, 3.9, .15, (3.6, .2, .9), "Dachowka")
    put(4.9, 3.9, .28, (2.6, .06, .28), "Rama")
    for side in ("left", "right", "back"):
        p = m.facade(side, w, d)
        for u in (-4, 0, 4):
            m.window(p, u, 3.3, 2.2, 1.2)
    return m.finish()


# ------------------------------------------------------------------ Eksport

def export(obj, folder):
    os.makedirs(os.path.join(MODELS, folder), exist_ok=True)
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.export_scene.fbx(
        filepath=os.path.join(MODELS, folder, obj.name + ".fbx"), use_selection=True,
        object_types={"MESH"}, apply_scale_options="FBX_SCALE_ALL", bake_space_transform=True,
        axis_forward="-Z", axis_up="Y", mesh_smooth_type="FACE", bake_anim=False)


def main():
    bpy.ops.object.select_all(action="SELECT")
    bpy.ops.object.delete()
    vehicles = [car(), wheel()]
    buildings = [f() for f in (townhouse, apartments, house, office, shop, workshop)]
    for o in vehicles:
        export(o, "Samochod")
    for o in buildings:
        export(o, "Budynki")
    # Dopiero po eksporcie rozstawiamy modele obok siebie, żeby były wygodne do oglądania.
    vehicles[1].location = (2.5, 0, .35)
    for i, o in enumerate(buildings):
        o.location = (20 + 22 * i, 0, 0)
    for o in vehicles + buildings:
        xs = [v.co for v in o.data.vertices]
        size = [round(max(c[k] for c in xs) - min(c[k] for c in xs), 2) for k in range(3)]
        print(f"MODEL {o.name}: {size} m, {len(o.data.polygons)} trójkątów")
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(HERE, "modele.blend"), compress=True)


if __name__ == "__main__":
    main()
