// GLTFLoader conserve les espaces et les accents de material.name. Les noms
// des objets, en revanche, sont modifiés et varient entre les deux rames.
function palette(groups) {
  const table = new Map();
  for (const [type, names] of Object.entries(groups)) {
    for (const name of names) table.set(name, type);
  }
  return table;
}

const palettes = {
  corniche: palette({
    ground: ['2D7493', '296D89', '335C74', '216F80', '245573'],
    plaster: [
      'FFF5D6', 'F3C28B', 'D89B72', 'AB573D', 'C76344', 'AC4131',
      'BC795A', '795E60', 'B2755C', 'E98D6A', 'F7C35C', 'FCC17B', 'ED935D',
    ],
    metal: [
      '173A56', '0F2338', '233F60', '224976', 'FE6E2F', '23BCB4',
      '167C88', '2465B1', 'EC5543', 'FFCE48', 'F3AC42',
    ],
    glass: ['294760'],
    plant: ['648D44', '3A8853', 'A8C444', '215D49', 'BC456E', 'F07588'],
    water: ['128DAF', '14AAC0', '23C6C9', '1DA9B3', '44CCCC', '63DFCF', 'C6FFF6', '4BCFD4'],
    rock: ['69A8C6', '71BCD5', '90D1DF'],
    skip: ['7FD8CF', 'FFFFF9', 'FFF399!', '89FFF4!', 'FFF5D0!'],
  }),
  minuit: palette({
    // Grès bleu utilise des couleurs par sommet pour la lumière du quai.
    ground: ['Grès bleu', 'Asphalte'],
    plaster: ['Béton de quai', 'Frêne huilé'],
    metal: [
      'Obsidienne', 'Bleu pétrole', 'Émail nuit', 'Indigo clair', 'Coque',
      'Coque bleue', 'Acier bleu', 'Acier lagon', 'Rails', 'Vermillon',
      'Lagune', 'Laiton', 'Framboise', 'Porcelaine',
      'Oxydation', 'Laque usée', 'Fonte', 'Acier grisé',
    ],
    glass: ['Verre fumé', 'Baies lilas', 'Baies lagon', 'Reflet ambre', 'Reflet menthe'],
    skip: [
      'Néon violet', 'Néon ambre', 'Néon menthe', 'Néon groseille', 'Néon ivoire',
      'Néon glace', 'Néon azur', 'Néon miel', 'Veilleuse mauve', 'Veilleuse bleue',
      'Brume azur', 'Brume mauve', 'Brume nuit', 'Enseigne jade', 'Enseigne carmin',
      'Enseigne indigo', 'Bandage', 'Papier journal',
    ],
  }),
  barrage: palette({
    ground: ['Piste', 'Couloir'],
    plaster: ['Mur à l’ombre', 'Mur en lumière', 'Ciment'],
    metal: [
      'Ombre', 'Acier', 'Ardoise', 'Brique', 'Émail', 'Mandarine', 'Galva',
      'Pétrole', 'Lagon', 'Ambre', 'Ocre',
    ],
    rock: Array.from({ length: 8 }, (_, i) => 'Roche ' + i),
    water: ['Lac', 'Lagune', 'Écume', 'Vague'],
    skip: ['Balise', 'Signal', 'Joie', 'Boost mandarine', 'Boost lagon', 'Peinture', 'Gomme'],
  }),
};

export function surface(key, mesh) {
  const name = mesh?.material?.name;
  return palettes[key]?.get(name) ?? 'skip';
}
