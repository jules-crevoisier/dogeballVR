"""Regroupe les pièces Blender par matériau. Les mouvements des pièces sont
stockés sur UV2 pour le shader balles_studio, sans toucher au dépliage UV1.
Relancer avec Python 3 après avoir exporté les trois ballons de studio.
"""
import json
import math
import shutil
import struct
import sys
from pathlib import Path

SOURCE = Path(sys.argv[1]) if len(sys.argv)>1 else Path.home() / "Documents/Dogeball-Studio/Balle"
DEST = Path(__file__).resolve().parents[3] / "assets/studio/Balles"


def motion(name, offset):
    side = -1 if "Dos" in name else 1
    if name.startswith("Iris"):
        assert abs(math.hypot(*offset[:2])-.033) < .00001
        return (side * 10, math.atan2(offset[1],offset[0]))
    if name.startswith("Verrou"):
        return (-side * 1.44, side * .61)
    if name.startswith("Lentille"):
        return (-side * .54, 0)
    # Les turbines du GLB sont filles des rotors, d'où les vitesses cumulées.
    return ({"Roulement": .64, "RotorDos": -2.7, "Rotor": 2.7,
             "Noyau": math.radians(-300), "Turbine": math.radians(210-150),
             "TurbineSecondaire": math.radians(-150+60),
             "RotorSecondaire": math.radians(-150), "Coque":0, "Carcasse":0}[name],0)


def pack(name):
    data=(SOURCE/(name+".glb")).read_bytes()
    size=struct.unpack_from("<I",data,12)[0]
    doc=json.loads(data[20:20+size])
    source=memoryview(data)[28+size:]
    dst=bytearray()
    views=[]
    accessors=[]
    primitives=[]
    fmt={"SCALAR":1,"VEC2":2,"VEC3":3,"VEC4":4}

    def read(index):
        a=doc["accessors"][index]
        v=doc["bufferViews"][a["bufferView"]]
        assert "byteStride" not in v
        form="<"+str(fmt[a["type"]])+{5126:"f",5123:"H",5125:"I",5121:"B"}[a["componentType"]]
        pos=v.get("byteOffset",0)+a.get("byteOffset",0)
        return list(struct.iter_unpack(form,source[pos:pos+a["count"]*struct.calcsize(form)]))

    def view(buf):
        views.append({"buffer":0,"byteOffset":len(dst),"byteLength":len(buf)})
        dst.extend(buf)
        dst.extend(bytes(-len(dst)%4))
        return len(views)-1

    def write(items, kind):
        pos = kind=="POSITION"
        n=len(items[0])
        indices = kind=="indices"
        code = struct.Struct("<"+str(n)+("H" if indices else "f"))
        a={"bufferView":view(b"".join(code.pack(*v) for v in items)),
           "count":len(items),"type":"SCALAR" if indices else "VEC"+str(n),
           "componentType":5123 if indices else 5126}
        if pos:
            a.update(min=list(map(min,zip(*items))),max=list(map(max,zip(*items))))
        accessors.append(a)
        return len(accessors)-1

    for image in doc["images"]:
        src=doc["bufferViews"][image["bufferView"]]
        start=src.get("byteOffset",0)
        image["bufferView"]=view(source[start:start+src["byteLength"]])
    for slot in range(len(doc["materials"])):
        values={k:[] for k in ["POSITION","NORMAL","TEXCOORD_0","TEXCOORD_1"]}
        if name=="Kinetic": values["TANGENT"]=[]
        indices=[]
        for node in doc["nodes"]:
            if "mesh" not in node: continue
            assert not {"matrix","scale","rotation"} & node.keys()
            offset=node.get("translation",[0,0,0])
            cmd=motion(node["name"],offset)
            if name=="Plasma" and node["name"]=="Rotor": cmd=(math.radians(210),0)
            for p in doc["meshes"][node["mesh"]]["primitives"]:
                if p["material"]!=slot: continue
                attrs=p["attributes"]
                base=len(values["POSITION"])
                indices.extend((x+base,) for x, in read(p["indices"]))
                positions=read(attrs["POSITION"])
                for v in positions: values["POSITION"].append(tuple(x+y for x,y in zip(v,offset)))
                values["TEXCOORD_1"].extend([cmd]*len(positions))
                for attr in values.keys()-{"POSITION","TEXCOORD_1"}:
                    values[attr].extend(read(attrs[attr]) if attr in attrs else [(0,0)]*len(positions))
        primitives.append({"material":slot,"attributes":{k:write(v,k) for k,v in values.items()},
                           "indices":write(indices,"indices")})
    doc.update(scene=0,scenes=[{"nodes":[0]}],nodes=[{"name":name,"mesh":0}],
               meshes=[{"name":name,"primitives":primitives}],accessors=accessors,
               bufferViews=views,buffers=[{"byteLength":len(dst)}])
    meta=json.dumps(doc,separators=(",",":")).encode()
    meta+=b" "*(-len(meta)%4)
    header=struct.pack("<4sIII4s",b"glTF",2,28+len(meta)+len(dst),len(meta),b"JSON")
    (DEST/(name+".glb")).write_bytes(header+meta+struct.pack("<I4s",len(dst),b"BIN\0")+dst)
    print(name,len(primitives),"surfaces",sum(accessors[p["indices"]]["count"] for p in primitives)//3,"triangles")


if __name__=="__main__":
    DEST.mkdir(parents=True,exist_ok=True)
    shutil.copyfile(SOURCE/"Core-Quest.glb",DEST/"Core.glb")
    pack("Kinetic")
    pack("Plasma")
