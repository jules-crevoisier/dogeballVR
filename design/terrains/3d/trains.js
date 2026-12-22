// Les voitures et leurs bogies restent solidaires dans les deux groupes Blender.
// Les axes Blender X et glTF X coïncident. Le nez du Corail pointe vers -X.
export function trains(field) {
  const lines = {
    Minuit_Corail: { sign: -1, stop: 4200, run: 7150, travel: 44 },
    Minuit_Lagon:  { sign:  1, stop: 7300, run: 6360, travel: 36 },
  };
  const actors = [];
  field.traverse(group => {
    if (!Object.hasOwn(lines, group.name)) return;
    const meshes = [];
    group.traverse(part => {
      if (part.isMesh) meshes.push(part);
    });
    if (meshes.length) actors.push({ ...lines[group.name], group, x: group.position.x });
  });
  return t => {
    for (const { group, x, sign, stop, run, travel } of actors) {
      const progress = (Math.max(0, t) % (stop + run * 2) - stop) / run;
      // Départ à vitesse nulle, puis arrivée et freinage à l'autre bout de la
      // ligne. À mi-cycle la rame est entièrement dissimulée dans les tunnels.
      const u = progress <= 0 ? 0 : (progress < 1 ? progress : progress - 2);
      group.position.x = x + sign * travel * Math.sign(u) * (1 - Math.cos(u * Math.PI / 2));
    }
  };
}
