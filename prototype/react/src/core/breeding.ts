// Mesmas contas de BreedingScore.cs do app, sem traits, limite de nível e pares/ímpares. Os dados são fictícios.
import { LEVEL_STATS, type Creature, type StatId } from './data'
import type { BreedingPrefs, Mode } from './store'

/** Chance de o filhote herdar o nível maior entre os pais, por stat. */
export const HIGHER = 0.55
export const MUTATION = 1 - (1 - 0.025) ** 3
export const MODES: [Mode, string, string][] = [
  ['seguro', 'Juntar recordes', 'Prefere pares que somam recordes diferentes'],
  ['sorte', 'Arriscar tudo', 'Prefere pares que podem reunir mais recordes'],
  ['proxima', 'Melhor próxima geração', 'Prefere o filhote mais forte na média'],
]
export const WEIGHTS: [string, number][] = [['Ignorar', 0], ['Normal', 1], ['Importante', 2]]
const wild = (c: Creature, s: StatId) => c.levels[s]?.[0] ?? 0

export interface PairStat { id: StatId; mother: number; father: number; high: number; low: number; chance: number; best: boolean; from: 'mãe' | 'pai' | 'os dois' }
export interface Pair { id: string; mother: Creature; father: Creature; score: number; stats: PairStat[]; records: PairStat[]; chance: number; min: number; max: number; joins: boolean }

export function suggest(library: Creature[], prefs: BreedingPrefs) {
  const { mode, weights } = prefs
  const all = library.filter(c => c.species === prefs.species)
  const usable = all.filter(c => c.status === 'Disponível' || (prefs.cryo && c.status === 'Em criopod'))
  const females = usable.filter(c => c.sex === 'Fêmea'), males = usable.filter(c => c.sex === 'Macho')
  const used = LEVEL_STATS.filter(s => weights[s] > 0)
  const best = Object.fromEntries(LEVEL_STATS.map(s => [s, Math.max(0, ...usable.map(c => wild(c, s)))])) as Record<StatId, number>

  const pairs = females.flatMap(mother => males.map((father): Pair => {
    const stats = LEVEL_STATS.map((id): PairStat => {
      const m = wild(mother, id), f = wild(father, id), high = Math.max(m, f)
      return { id, mother: m, father: f, high, low: Math.min(m, f), chance: m === f ? 1 : HIGHER, best: high === best[id] && high > 0, from: m === f ? 'os dois' : m > f ? 'mãe' : 'pai' }
    })
    const count = (c: Creature) => used.filter(s => wild(c, s) === best[s]).length
    const records = stats.filter(s => s.best && weights[s.id] > 0)
    const joins = count(mother) < records.length && count(father) < records.length
    let score = 0
    for (const s of stats) {
      let part = (weights[s.id] * (HIGHER * s.high + (1 - HIGHER) * s.low)) / 40
      if (mode === 'sorte') part *= !s.best ? 0.01 : s.mother === s.father ? 1.142 : 1
      if (mode === 'seguro') part *= 0.01
      score += part
    }
    if (mode === 'seguro') {
      score += (joins ? 1 : 0.1) * records.reduce((n, s) => n + (s.chance === 1 ? 1 : HIGHER), 0)
      // Se já existe uma criatura com os mesmos recordes, o par vale menos
      const exists = (list: Creature[]) => list.some(c => records.every(s => wild(c, s.id) === s.high))
      score *= exists(males) ? 0.4 : exists(females) ? 0.8 : 1
    }
    return {
      id: `${mother.id}+${father.id}`, mother, father, score, stats, records, joins, chance: records.reduce((n, s) => n * s.chance, 1),
      min: 1 + stats.reduce((n, s) => n + s.low, 0), max: 1 + stats.reduce((n, s) => n + s.high, 0),
    }
  })).sort((a, b) => b.score - a.score)
  return { pairs, females, males, best, used, all, inCryo: all.filter(c => c.status === 'Em criopod'), noSex: usable.filter(c => c.sex !== 'Fêmea' && c.sex !== 'Macho') }
}
