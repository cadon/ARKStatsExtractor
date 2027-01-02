// Protótipo: os resultados são fixos e fictícios. Nenhum cálculo do app real é feito aqui.

export const STATS = [
  ['vida', 'Vida'], ['estamina', 'Estamina'], ['oxigenio', 'Oxigênio'], ['comida', 'Comida'],
  ['peso', 'Peso'], ['dano', 'Dano (%)'], ['torpor', 'Torpor'],
] as const
export type StatId = (typeof STATS)[number][0]
export type Levels = Partial<Record<StatId, [wild: number, tamed: number, mutation: number]>>
export type Origin = 'selvagem' | 'domada' | 'criada'

/** Stats que têm níveis para comparar (o torpor só confirma a soma). */
export const LEVEL_STATS = STATS.map(s => s[0]).filter(id => id !== 'torpor')
export const statName = (id: StatId) => STATS.find(s => s[0] === id)![1].replace(' (%)', '')
export const ORIGINS: [Origin, string][] = [['selvagem', 'Selvagem'], ['domada', 'Domada'], ['criada', 'Criada por você']]
export const originName = (o: Origin) => ORIGINS.find(x => x[0] === o)![1]
export const SPECIES = ['Rex', 'Raptor', 'Argentavis', 'Giganotosaurus', 'Therizinosaur']
export const STATUSES = ['Disponível', 'Em criopod', 'Indisponível', 'Morta']

export interface Example {
  file: string; when: string; name: string; species: string; sex: string; origin: Origin; level: number
  te?: number; imprint?: number; values: Record<StatId, number>; levels: Levels; options?: Levels[]; failsWith?: 'multiplicadores'
}
export type ExampleId = 'unico' | 'escolha' | 'falha'

export const EXAMPLES: Record<ExampleId, Example> = {
  unico: {
    file: 'Rex_Aurora.ini', when: 'há 2 minutos', name: 'Aurora', species: 'Rex', sex: 'Fêmea', origin: 'domada', level: 223, te: 98,
    values: { vida: 9460, estamina: 1890, oxigenio: 645, comida: 13800, peso: 870, dano: 315, torpor: 22475 },
    levels: { vida: [38, 0, 0], estamina: [35, 0, 0], oxigenio: [33, 0, 0], comida: [36, 0, 0], peso: [37, 0, 0], dano: [43, 0, 0] },
  },
  escolha: {
    file: 'Rex_Trovao.ini', when: 'há 10 minutos', name: 'Trovão', species: 'Rex', sex: 'Macho', origin: 'domada', level: 233, te: 97,
    values: { vida: 11350, estamina: 1890, oxigenio: 645, comida: 13800, peso: 870, dano: 368, torpor: 22475 },
    levels: { estamina: [35, 0, 0], oxigenio: [33, 0, 0], comida: [36, 0, 0], peso: [37, 0, 0] },
    options: [{ vida: [38, 5, 0], dano: [43, 5, 0] }, { vida: [40, 3, 0], dano: [41, 7, 0] }],
  },
  falha: {
    file: 'Rex_Brasa.ini', when: 'ontem', name: 'Brasa', species: 'Rex', sex: 'Fêmea', origin: 'criada', level: 250, imprint: 100,
    values: { vida: 11000, estamina: 2100, oxigenio: 645, comida: 13800, peso: 910, dano: 370, torpor: 25100 },
    levels: { vida: [45, 0, 0], estamina: [40, 0, 0], oxigenio: [33, 0, 0], comida: [36, 0, 0], peso: [41, 0, 0], dano: [50, 0, 4] },
    failsWith: 'multiplicadores',
  },
}

export interface Creature {
  id: string; name: string; species: string; sex: string; level: number; origin: Origin; status: string
  owner: string; tribe: string; mother: string; father: string; notes: string; levels: Levels; source?: ExampleId
  generation?: number; colors?: number[]; cooldown?: string
}

/** Algumas cores do jogo, só para o protótipo. */
export const COLORS: Record<number, [name: string, hex: string]> = {
  4: ['amarelo', '#ffff00'], 12: ['vermelho-claro', '#ff7168'], 14: ['preto', '#3a3a3a'], 22: ['laranja-escuro', '#8c5530'], 35: ['cinza', '#5a5a5a'],
  41: ['marrom', '#8a7663'], 47: ['bege', '#a5a28a'], 69: ['violeta-escuro', '#740046'], 74: ['coral', '#ff5a36'], 86: ['verde-pinheiro', '#135c2f'],
}

const seed = (name: string, species: string, sex: string, origin: Origin, status: string, owner: string, wild: number[], extra: Partial<Creature> = {}): Creature => ({
  id: name, name, species, sex, origin, status, owner, tribe: 'Tribo Exemplo', mother: '', father: '', notes: '',
  level: 1 + wild.reduce((a, b) => a + b, 0),
  levels: Object.fromEntries(LEVEL_STATS.map((s, i) => [s, [wild[i], 0, 0]])) as Levels, ...extra,
})
//                                             vida est oxi com peso dano
export const LIBRARY: Creature[] = [
  seed('Titã', 'Rex', 'Macho', 'domada', 'Disponível', 'Jogador A', [40, 36, 36, 38, 36, 39], { colors: [47, 35, 14, 41, 47, 22] }),
  seed('Safira', 'Rex', 'Fêmea', 'domada', 'Disponível', 'Jogador A', [34, 41, 34, 34, 39, 36], { colors: [74, 35, 14, 22, 47, 4] }),
  seed('Granito', 'Rex', 'Macho', 'domada', 'Em criopod', 'Jogador B', [35, 33, 30, 34, 36, 42], { colors: [86, 14, 14, 41, 35, 69] }),
  seed('Nevasca', 'Rex', 'Fêmea', 'criada', 'Disponível', 'Jogador A', [37, 35, 36, 38, 31, 40], { generation: 1, colors: [47, 47, 35, 14, 47, 12], cooldown: '3 h 20 min' }),
  seed('Carvão', 'Rex', 'Macho', 'criada', 'Disponível', 'Jogador B', [33, 41, 29, 31, 39, 37], { generation: 2, colors: [14, 14, 14, 35, 14, 74] }),
  seed('Flecha', 'Raptor', 'Fêmea', 'domada', 'Disponível', 'Jogador B', [31, 38, 27, 29, 25, 40]),
  seed('Cometa', 'Raptor', 'Macho', 'criada', 'Disponível', 'Jogador A', [31, 41, 28, 30, 25, 40], { mother: 'Flecha', generation: 1, cooldown: '45 min' }),
  seed('Brisa', 'Argentavis', 'Fêmea', 'domada', 'Disponível', 'Jogador A', [36, 39, 24, 30, 44, 33], { notes: 'Usada para carregar metal.' }),
  seed('Ventania', 'Argentavis', 'Macho', 'selvagem', 'Indisponível', 'Jogador B', [28, 30, 22, 27, 31, 26]),
  seed('Colosso', 'Giganotosaurus', 'Macho', 'domada', 'Em criopod', 'Jogador A', [33, 29, 31, 35, 30, 38]),
  seed('Foice', 'Therizinosaur', 'Fêmea', 'domada', 'Disponível', 'Jogador B', [42, 34, 25, 36, 33, 41]),
  seed('Garra', 'Therizinosaur', 'Macho', 'domada', 'Morta', 'Jogador A', [30, 31, 27, 33, 29, 37]),
]

export const fmt = (n: number) => n.toLocaleString('pt-BR')
export const listText = (items: string[]) => new Intl.ListFormat('pt-BR').format(items)
export const wildTotal = (l: [number, number, number]) => l[0] + l[2]
export function parseNum(text: string) {
  const s = text.trim().replace(/\s|%/g, '')
  return s === '' ? NaN : Number(s.includes(',') ? s.replace(/\./g, '').replace(',', '.') : s.replace(/\.(?=\d{3}(\D|$))/g, ''))
}
export function topStat(levels: Levels): [StatId, number] {
  const [id, l] = (Object.entries(levels) as [StatId, [number, number, number]][]).sort((a, b) => wildTotal(b[1]) - wildTotal(a[1]))[0]
  return [id, wildTotal(l)]
}
