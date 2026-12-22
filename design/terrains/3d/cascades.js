import * as T from 'three';

// Le Barrage. Après chargement glTF, x suit le terrain et Y pointe vers le haut.
// Deux rotors et trois lots d'instances, sans texture ni requête réseau.
const clocks = new WeakMap();
const gates = [-12.66, -3.9, 3.9, 12.66];

function softMask() {
  const size = 48, data = new Uint8Array(size * size * 4);
  for (let y = 0; y < size; ++y) {
    for (let x = 0; x < size; ++x) {
      const px = (x + .5) * 2 / size - 1, py = (y + .5) * 2 / size - 1;
      const weight = Math.max(0, 1 - px * px - py * py) ** 2;
      data.set([255, 255, 255, 255 * weight], (y * size + x) * 4);
    }
  }
  const mask = new T.DataTexture(data, size, size);
  mask.magFilter = mask.minFilter = T.LinearFilter;
  mask.needsUpdate = true;
  return mask;
}

// Profil des quatre lèvres de vanne défini dans barrage.py.
function forward(drop) {
  if (drop < .104) return drop * .42 / .104;
  if (drop < .426) return .42 + (drop - .104) * .391 / .322;
  if (drop < 1.13) return .811 + (drop - .426) * .247 / .704;
  if (drop < 2.10) return 1.058 + (drop - 1.13) * .167 / .97;
  return 1.225 + (drop - 2.10) * .037;
}

export function cascades(field) {
  if (clocks.has(field)) return clocks.get(field);
  const rotors = [-1, 1].map((sign, i) => {
    const pivot = new T.Group();
    pivot.name = 'Axe' + i;
    pivot.position.set(sign * 8.224, 2.26, -8.89);
    field.add(pivot);
    return pivot;
  });
  const blades = [];
  field.traverse(node => {
    if (!node.isMesh) return;
    if (node.name.startsWith('Rotor')) blades.push(node);
    // Conserver les filets fixes pour la version sans animation du GLB.
    if (node.name.startsWith('Jets')) node.visible = false;
  });
  for (const mesh of blades) {
    const pivot = rotors[mesh.name.startsWith('Rotor1') ? 1 : 0];
    pivot.attach(mesh);
  }

  let state = 1924;
  const rand = () => (state = (Math.imul(1664525, state) + 1013904223) >>> 0) / 4294967296;
  function lot(name, geometry, material, count, spread) {
    const mesh = new T.InstancedMesh(geometry, material, gates.length * count);
    mesh.name = name;
    mesh.instanceMatrix.setUsage(T.DynamicDrawUsage);
    mesh.frustumCulled = false;
    field.add(mesh);
    const seeds = Array.from({length: mesh.count}, (_, i) => ({
      x: gates[Math.floor(i / count)] + spread * (rand() - .5),
      speed: .85 + rand() * .32, phase: rand(), size: .62 + .64 * rand(),
      curl: rand() * 2 - 1, depth: rand(),
    }));
    return { mesh, seeds };
  }
  const streaks = lot('Filets', new T.BoxGeometry(), new T.MeshBasicMaterial({
    color: 0xd7fff7, transparent: true, opacity: .76, depthWrite: false
  }), 37, 3.76);
  const mist = lot('Embruns', new T.PlaneGeometry(), new T.MeshBasicMaterial({
    color: 0xbbfdef, transparent: true, opacity: .19, depthWrite: false,
    map: softMask(), side: T.DoubleSide, forceSinglePass: true
  }), 23, 4.65);
  const spray = lot('Perles', new T.IcosahedronGeometry(1, 0), new T.MeshBasicMaterial({
    color: 0xe9fffb
  }), 40, 3.88);

  const stamp = new T.Object3D();
  function write(batch, i) {
    stamp.updateMatrix();
    batch.mesh.setMatrixAt(i, stamp.matrix);
  }
  function update(ms) {
    const t = ms * .001;
    rotors[0].rotation.z = -.84 * t;
    rotors[1].rotation.z = -.78 * t;
    for (let i = 0; i < streaks.seeds.length; ++i) {
      const s = streaks.seeds[i], u = (s.phase + t * .58 * s.speed) % 1;
      // Accélération de la lame d'eau puis étirement avant l'impact.
      const rise = Math.min(1, u * 13, (1 - u) * 12);
      const h = 11.10 * (.17 * u + .83 * u * u);
      const reach = forward(h);
      stamp.position.set(s.x + .028 * Math.sin(s.phase * 21 + 7 * u),
                         4.661 - h, -10.34 + reach + .072 + .115 * s.depth);
      stamp.rotation.set(-Math.atan2(forward(h + .09) - reach, .09), 0, 0);
      stamp.scale.set(.068 * s.size * rise, (.23 + 1.15 * u) * s.size * rise, .036);
      write(streaks, i);
    }
    for (let i = 0; i < mist.seeds.length; ++i) {
      const s = mist.seeds[i], lip = i % 4 === 0;
      const u = (s.phase + t * s.speed * (lip ? .52 : .29)) % 1;
      const size = (lip ? 1.2 : 3.85) * s.size * Math.sin(Math.PI * u);
      stamp.position.set(s.x + s.curl * u * .94, (lip ? 4.47 : -6.31) + u * (lip ? .55 : 2.62),
                         (lip ? -9.93 : -8.58) + .43 * s.depth + u * 1.21);
      stamp.rotation.set(-.36, s.curl * 1.27, .45 * s.phase + .31 * t);
      stamp.scale.set(size, size * .82, 1);
      write(mist, i);
    }
    for (let i = 0; i < spray.seeds.length; ++i) {
      const s = spray.seeds[i], lip = i % 3 === 0;
      const u = (s.phase + t * s.speed * (lip ? 1.43 : .79)) % 1;
      const r = (lip ? .038 : .060) * s.size * Math.sin(u * Math.PI);
      const h = lip ? 4.63 + u * (.83 - 2.62 * u) : -6.18 + u * (1 - u) * 5.76 * s.size;
      stamp.position.set(s.x + u * s.curl * .62, h, (lip ? -10.12 : -8.7) + u * (1.35 + s.depth));
      stamp.rotation.set(0, 0, 0);
      stamp.scale.set(r, r * 1.56, r);
      write(spray, i);
    }
    streaks.mesh.instanceMatrix.needsUpdate = mist.mesh.instanceMatrix.needsUpdate =
      spray.mesh.instanceMatrix.needsUpdate = true;
  }
  update(0);
  clocks.set(field, update);
  return update;
}

