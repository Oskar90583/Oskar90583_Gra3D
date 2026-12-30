"""Tworzy klockowe modele (auto, postać, budynki, drzewa) w Blenderze i eksportuje je do FBX.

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
    "Lakier": (.96, .27, .24), "Szyba": (.2, .27, .4), "Ciemny": (.2, .21, .28), "Metal": (.72, .76, .82),
    "Guma": (.15, .15, .2), "Swiatlo": (1, .93, .55), "Swiatlo tylne": (.75, .1, .15), "Linie": (1, 1, 1),
    "Sciana": (1, .82, .45), "Rama": (1, 1, 1), "Okno": (.36, .72, .92), "Dachowka": (.93, .4, .3),
    "Dach": (.42, .45, .58), "Markiza": (.12, .75, .68), "Beton": (.82, .83, .87), "Drewno": (.62, .4, .28),
    "Cegla": (.9, .5, .4), "Liscie": (.36, .74, .3), "Liscie jasne": (.55, .85, .35), "Skora": (1, .8, .64),
    "Czapka": (1, .74, .18), "Koszula": (.1, .66, .62), "Spodnie": (.25, .28, .5), "Karton": (.85, .64, .4), "Tasma": (.97, .9, .7),
    "Kwiat": (1, .5, .7),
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

    def steps(self, w, d, z, h, mat, n=4, over=.5):
        """Klockowy dach: coraz węższe stopnie zamiast skosu."""
        for i in range(n):
            depth = (d + 2 * over) * (1 - i / n)
            self.box((0, 0, z + h * (i + .5) / n), (w + 2 * over - .02 * i, depth, h / n), mat)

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

    def window(self, put, u, z, w=1.7, h=1.7):
        put(u, z, .04, (w + .5, .3, h + .5), "Rama")
        put(u, z, .1, (w, .3, h), "Okno")
        put(u - w * .25, z + h * .25, .12, (w * .28, .3, h * .28), "Rama")  # klockowy odblask
        put(u, z - h / 2 - .35, .2, (w + .8, .5, .25), "Beton")

    def door(self, put, u, w=1.6, h=2.4, mat="Drewno"):
        put(u, h / 2 + .15, .04, (w + .5, .3, h + .3), "Rama")
        put(u, h / 2, .1, (w, .3, h), mat)
        put(u + w * .3, h * .45, .22, (.18, .2, .18), "Swiatlo")
        put(u, .12, .6, (w + 1, 1.2, .24), "Beton")

    def awning(self, put, u, z, w, mat="Markiza"):
        """Markiza w paski z dwóch stopni."""
        n = max(3, int(w / .8))
        for i in range(n):
            x, step = u - w / 2 + w * (i + .5) / n, w / n
            put(x, z, .4, (step, .8, .3), mat if i % 2 == 0 else "Rama")
            put(x, z - .3, .8, (step, .8, .3), mat if i % 2 == 0 else "Rama")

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


# ------------------------------------------------------------------ Samochód i postać

def car():
    m = Model("Samochod")
    m.box((0, 0, .5), (1.1, 3.8, .4), "Ciemny")                 # podwozie
    m.box((0, 0, .9), (1.8, 4.1, .4), "Lakier")                 # pas nad kołami
    for y, d in ((-1.89, .32), (0, 1.7), (1.89, .32)):          # przerwy na koła
        m.box((0, y, .5), (1.8, d, .4), "Lakier")
    for y in (-2.08, 2.08):
        m.box((0, y, .42), (1.9, .24, .24), "Metal")
    # Kabina
    m.box((0, .35, 1.4), (1.6, 2.4, .6), "Lakier")
    m.box((0, -.86, 1.4), (1.36, .08, .46), "Szyba")
    m.box((0, 1.56, 1.4), (1.36, .08, .46), "Szyba")
    for s in (-1, 1):
        m.box((s * .8, -.24, 1.4), (.08, .9, .46), "Szyba")
        m.box((s * .8, .92, 1.4), (.08, .95, .46), "Szyba")
        m.box((s * 1.0, -.72, 1.2), (.24, .16, .2), "Lakier")
        m.box((s * .6, -2.06, .9), (.36, .1, .24), "Swiatlo")
        m.box((s * .66, 2.06, .9), (.3, .1, .24), "Swiatlo tylne")
        for y in (.0, 1.1):
            m.box((s * .91, y, .95), (.06, .24, .08), "Metal")
    m.box((0, .35, 1.77), (1.7, 2.5, .14), "Rama")               # biały dach
    m.box((0, -2.06, .88), (.6, .08, .16), "Ciemny")
    m.box((0, -2.21, .42), (.6, .04, .16), "Linie")
    m.box((0, 2.21, .42), (.6, .04, .16), "Linie")
    # Paczki na dachu, bo to auto dostawcze
    m.box((-.25, .3, 2.08), (.8, .9, .48), "Karton")
    m.box((-.25, .3, 2.08), (.16, .92, .5), "Tasma")
    m.box((.45, .75, 1.99), (.5, .6, .3), "Karton")
    m.box((.45, .75, 1.99), (.12, .62, .32), "Tasma")
    return m.finish()


def wheel():
    m = Model("Kolo")
    def disc(r, half, n, mat):
        ring = [(r * math.cos(2 * math.pi * (i + .5) / n), r * math.sin(2 * math.pi * (i + .5) / n)) for i in range(n)]
        m.hull([(-half, *p) for p in ring], [(half, *p) for p in ring], mat)
    disc(.36, .14, 8, "Guma")
    m.box((0, 0, 0), (.32, .3, .3), "Rama")
    m.box((0, 0, 0), (.34, .12, .12), "Metal")
    return m.finish()


def courier():
    m = Model("Postac")
    for s in (-1, 1):
        m.box((s * .18, 0, .15), (.26, .32, .3), "Spodnie")
        m.box((s * .43, 0, .66), (.15, .3, .46), "Koszula")
        m.box((s * .43, 0, .38), (.14, .24, .12), "Skora")
        m.box((s * .2, -.36, 1.33), (.11, .05, .18), "Ciemny")
    m.box((0, 0, .63), (.7, .48, .66), "Koszula")
    m.box((0, 0, 1.28), (.78, .7, .66), "Skora")
    m.box((0, 0, 1.68), (.84, .76, .2), "Czapka")
    m.box((0, -.5, 1.62), (.7, .3, .1), "Czapka")
    m.box((0, .46, .74), (.6, .44, .58), "Karton")
    m.box((0, .46, .74), (.14, .46, .6), "Tasma")
    return m.finish()


# ------------------------------------------------------------------ Otoczenie

def tree(name, tiers, trunk=1.0, leaf="Liscie"):
    m = Model(name)
    m.box((0, 0, trunk / 2), (.5, .5, trunk), "Drewno")
    z = trunk
    for i, (size, h) in enumerate(tiers):
        m.box((0, 0, z + h / 2), (size, size, h), leaf if i % 2 == 0 else "Liscie jasne")
        z += h
    return m.finish()


def bush():
    m = Model("Krzak")
    m.box((0, 0, .35), (1.3, 1.0, .7), "Liscie")
    m.box((.2, .1, .8), (.7, .6, .3), "Liscie jasne")
    for p in ((-.4, -.3, .78), (.45, -.52, .5), (-.67, .1, .45), (.5, -.1, .98)):
        m.box(p, (.18, .18, .18), "Kwiat")
    return m.finish()


def lamp():
    m = Model("Latarnia")
    m.box((0, 0, .2), (.5, .5, .4), "Beton")
    m.box((0, 0, 2.2), (.2, .2, 3.8), "Ciemny")
    m.box((0, -.5, 4.1), (.2, 1.2, .2), "Ciemny")
    m.box((0, -.95, 3.9), (.5, .5, .3), "Swiatlo")
    return m.finish()


# ------------------------------------------------------------------ Budynki

SIDES = ("front", "right", "back", "left")


def rooftop(m, x, y, z):
    """Klimatyzator na dachu."""
    m.box((x, y, z + .5), (1.8, 1.5, 1.0), "Metal")
    m.box((x, y, z + 1.05), (1.1, .9, .12), "Ciemny")


def parapet(m, w, d, z, mat="Rama"):
    for s in (-1, 1):
        m.box((0, s * (d / 2 - .1), z + .35), (w + .4, .6, .7), mat)
        m.box((s * (w / 2 - .1), 0, z + .35), (.6, d - .8, .69), mat)
    m.box((0, 0, z + .06), (w - .7, d - .7, .12), "Dach")


def townhouse():
    m, w, d = Model("Kamienica"), 13, 12
    m.box((0, 0, 1.8), (w, d, 3.6), "Beton")
    m.box((0, 0, 6.6), (w, d, 6), "Sciana")
    m.box((0, 0, 3.6), (w + .5, d + .5, .35), "Rama")
    m.box((0, 0, 9.6), (w + .8, d + .8, .4), "Rama")
    m.steps(w, d, 9.8, 4.4, "Dachowka")
    for side in SIDES:
        put = m.facade(side, w, d)
        for z in (5.4, 8.1):
            for u in (-4, 0, 4):
                m.window(put, u, z, 1.8, 1.5)
        if side == "front":
            m.door(put, 0)
            for u in (-4, 4):
                m.window(put, u, 1.65, 3, 1.5)
                m.awning(put, u, 3.15, 4)
        else:
            for u in (-3.5, 3.5):
                m.window(put, u, 1.9, 1.7, 1.4)
    m.box((4, 2.6, 13.4), (1.3, 1.3, 3), "Cegla")
    m.box((4, 2.6, 15), (1.7, 1.7, .4), "Beton")
    return m.finish()


def apartments():
    m, w, d, floors = Model("Blok"), 14, 11, 4
    h = 3.2 * floors + .4
    m.box((0, 0, h / 2), (w, d, h), "Sciana")
    m.box((0, 0, .4), (w + .4, d + .4, .8), "Beton")
    parapet(m, w, d, h)
    for side in SIDES:
        put = m.facade(side, w, d)
        for k in range(floors):
            z = 2.2 + 3.2 * k
            for u in (-4.5, 0, 4.5) if side in ("front", "back") else (-2.7, 2.7):
                if side == "front" and k == 0 and u == 0:
                    m.door(put, 0, 2, 2.4, "Szyba")
                    put(0, 3.15, .8, (3.4, 1.6, .3), "Markiza")
                    continue
                m.window(put, u, z)
                if side == "front" and k and u:
                    put(u, z - 1.35, .8, (3.2, 1.6, .3), "Beton")
                    put(u, z - .8, 1.5, (3.2, .22, .8), "Markiza")
                    for s in (-1, 1):
                        put(u + s * 1.49, z - .8, .7, (.22, 1.38, .8), "Markiza")
    m.box((3, 1, h + 1.1), (3.2, 3.2, 2.2), "Beton")
    m.box((3, 1, h + 2.3), (3.7, 3.7, .3), "Dach")
    rooftop(m, -3.5, .5, h)
    return m.finish()


def house():
    m, w, d = Model("Dom"), 9.5, 9
    m.box((0, 0, 2.9), (w, d, 5.8), "Sciana")
    m.box((0, 0, .3), (w + .4, d + .4, .6), "Beton")
    m.steps(w, d, 5.8, 3.6, "Dachowka")
    m.box((6.6, .8, 1.5), (3.8, 6.4, 3), "Sciana")
    m.box((6.75, .8, 3.2), (4.1, 7, .4), "Dachowka")
    m.box((6.6, -2.45, 1.2), (2.9, .2, 2.3), "Rama")
    for i in range(3):
        m.box((6.6, -2.55, .6 + .7 * i), (2.5, .12, .2), "Metal")
    for side in SIDES:
        put = m.facade(side, w, d)
        for u in (-2.8, 2.8):
            m.window(put, u, 4.4, 1.6, 1.3)
            if side != "right":
                m.window(put, u, 1.8, 1.6, 1.3)
    put = m.facade("front", w, d)
    m.door(put, 0)
    put(0, 3.0, .8, (3, 1.6, .35), "Dachowka")
    m.box((-2.6, 2.2, 8.6), (1.2, 1.2, 2.8), "Cegla")
    m.box((-2.6, 2.2, 10.1), (1.5, 1.5, .3), "Beton")
    return m.finish()


def office():
    m = Model("Biurowiec")
    def block(w, d, z0, floors):
        for k in range(floors):
            z = z0 + 3.2 * k
            m.box((0, 0, z + .5), (w, d, 1.0), "Rama")
            m.box((0, 0, z + 2.1), (w - .5, d - .5, 2.2), "Okno")
            for side in SIDES:
                put, span = m.facade(side, w - .5, d - .5), w if side in ("front", "back") else d
                n = round(span / 3)
                for i in range(n):
                    u = -span / 2 + span * (i + .5) / n
                    put(u + .95, z + 2.1, .0, (.4, .3, 2.2), "Rama")
                    put(u - .5, z + 2.6, -.05, (.6, .16, .6), "Rama")
        top = z0 + 3.2 * floors
        m.box((0, 0, top + .2), (w, d, .4), "Rama")
        m.box((0, 0, top + .43), (w - 1, d - 1, .12), "Dach")
        return top + .45
    z = block(15, 14, 0, 2)
    z = block(11, 10, z, 3)
    put = m.facade("front", 15, 14)
    put(0, 1.4, .1, (3.6, .3, 2.8), "Szyba")
    put(0, 1.4, .2, (.2, .2, 2.8), "Metal")
    put(0, 3.0, .9, (5, 1.8, .4), "Markiza")
    rooftop(m, -2, 1, z)
    m.box((3, 2, z + .4), (1.2, 1.2, .8), "Beton")
    m.box((3, 2, z + 2), (.3, .3, 2.6), "Metal")
    m.box((3, 2, z + 3.5), (.5, .5, .5), "Lakier")
    return m.finish()


def shop():
    m, w, d = Model("Sklep"), 14, 11
    m.box((0, 0, 2.3), (w, d, 4.6), "Cegla")
    m.box((0, 0, .3), (w + .4, d + .4, .6), "Beton")
    parapet(m, w, d, 4.6)
    front = m.facade("front", w, d)
    for u in (-4.3, 4.3):
        m.window(front, u, 1.9, 3.8, 1.8)
        m.awning(front, u, 3.7, 4.8)
    m.door(front, 0, 2, 2.6, "Szyba")
    front(0, 5.9, .35, (6.4, .5, 1.9), "Markiza")
    # Klockowy szyld: paczka zamiast napisu
    front(-1.7, 5.9, .55, (1.2, .3, 1.2), "Karton")
    front(-1.7, 5.9, .62, (.3, .3, 1.2), "Tasma")
    for z, wide in ((6.3, 2.8), (5.9, 2.2), (5.5, 2.5)):
        front(.9 - (2.8 - wide) / 2, z, .5, (wide, .3, .22), "Rama")
    for side in ("left", "right", "back"):
        put = m.facade(side, w, d)
        for u in (-3, 3):
            m.window(put, u, 2.5)
    rooftop(m, -3.5, 1.5, 4.6)
    rooftop(m, 3, 2, 4.6)
    return m.finish()


def workshop():
    m, w, d = Model("Warsztat"), 15, 13
    m.box((0, 0, 2.6), (w, d, 5.2), "Sciana")
    m.box((0, 0, .4), (w + .4, d + .4, .8), "Beton")
    m.box((0, 0, 5.35), (w + .5, d + .5, .4), "Rama")
    for i in range(3):  # klockowy dach pilasty
        x = -5 + 5 * i
        m.box((x, 0, 6), (4.6, d - .6, .9), "Dach")
        m.box((x - .8, 0, 6.85), (3, d - 1.2, .8), "Dach")
        m.box((x - 2.35, 0, 6.35), (.3, d - 2, .9), "Okno")
    put = m.facade("front", w, d)
    for u in (-4.7, 0):
        put(u, 1.95, .1, (4.2, .3, 3.9), "Markiza")
        put(u, 1.8, .17, (3.4, .3, 3.5), "Metal")
        for k in range(4):
            put(u, .6 + .8 * k, .24, (3.4, .3, .2), "Rama")
    m.door(put, 4.9, 1.6, 2.3)
    put(4.9, 4, .2, (3.8, .4, 1.2), "Dachowka")
    put(4.9, 4, .32, (2.6, .3, .35), "Rama")
    for side in ("left", "right", "back"):
        p = m.facade(side, w, d)
        for u in (-3.8, 0, 3.8):
            m.window(p, u, 3, 2, 1.4)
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
    groups = {
        "Samochod": [car(), wheel()],
        "Postac": [courier()],
        "Otoczenie": [
            tree("Drzewo 1", [(2.4, 1.2), (1.8, 1.0), (1.1, .7)]),
            tree("Drzewo 2", [(2.2, 2.4), (1.5, .6)], trunk=1.2, leaf="Liscie jasne"),
            tree("Drzewo 3", [(2.6, .9), (2.1, .9), (1.6, .9), (1.0, .9)], trunk=.8),
            bush(), lamp()],
        "Budynki": [townhouse(), apartments(), house(), office(), shop(), workshop()],
    }
    for folder, objects in groups.items():
        for o in objects:
            export(o, folder)
            xs = [v.co for v in o.data.vertices]
            size = [round(max(c[k] for c in xs) - min(c[k] for c in xs), 2) for k in range(3)]
            print(f"MODEL {o.name}: {size} m, {len(o.data.polygons)} trójkątów")
    # Dopiero po eksporcie rozstawiamy modele obok siebie, żeby były wygodne do oglądania.
    x = 0
    for o in groups["Samochod"] + groups["Postac"] + groups["Otoczenie"]:
        o.location.x = x
        x += 4
    for o in groups["Budynki"]:
        x += 20
        o.location.x = x
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(HERE, "modele.blend"), compress=True)


if __name__ == "__main__":
    main()
