import { useMemo, useState } from 'react'
import { LEVEL_STATS, listText, parseNum, statName, wildTotal, type Creature, type StatId } from './data'
import { useApp } from './store'

export type SortKey = 'name' | 'level' | 'potential' | 'tops' | StatId
export interface Sort { key: SortKey; desc: boolean }
export interface StatFilter { stat: StatId; min: number }
const plain = (s: string) => s.normalize('NFD').replace(/\p{M}/gu, '').toLowerCase()
export const ANY = { species: 'Todas as espécies', sex: 'Todos os sexos' }
export const levelOf = (c: Creature, s: StatId) => (c.levels[s] ? wildTotal(c.levels[s]!) : 0)
export const sortName = (k: SortKey) => ({ name: 'Nome', level: 'Nível', potential: 'Potencial', tops: 'Recordes' } as Record<string, string>)[k] ?? statName(k as StatId)
/** Ex.: "Vida (maior primeiro), depois Dano (maior primeiro)". */
export const sortText = (sorts: Sort[]) => sorts.map(s => `${sortName(s.key)} (${s.key === 'name' ? (s.desc ? 'Z a A' : 'A a Z') : s.desc ? 'maior primeiro' : 'menor primeiro'})`).join(', depois ')

/** Filtros de situação, com contagem, no topo da tabela. */
export const STATUS_FILTERS = {
  all: { label: 'Todas', test: () => true },
  free: { label: 'Disponíveis', test: (c: Creature) => c.status === 'Disponível' },
  cryo: { label: 'Em criopod', test: (c: Creature) => c.status === 'Em criopod' },
  out: { label: 'Fora de uso', test: (c: Creature) => c.status === 'Indisponível' || c.status === 'Morta' },
}
export type StatusFilter = keyof typeof STATUS_FILTERS

export interface Rating { tops: StatId[]; /** Vazio quando não há outra criatura da espécie para comparar. */
  potential?: number }
/** Recordes e potencial de cada criatura, sempre dentro da própria espécie. */
export function rate(library: Creature[]): Map<string, Rating> {
  const out = new Map<string, Rating>()
  for (const [, same] of Map.groupBy(library, c => c.species)) {
    const best = (s: StatId) => Math.max(...same.map(c => levelOf(c, s)))
    const sum = LEVEL_STATS.reduce((n, s) => n + best(s), 0)
    for (const c of same) out.set(c.id, {
      tops: same.length > 1 ? LEVEL_STATS.filter(s => levelOf(c, s) === best(s)) : [],
      potential: same.length < 2 ? undefined : Math.floor((100 * LEVEL_STATS.reduce((n, s) => n + levelOf(c, s), 0)) / sum),
    })
  }
  return out
}

export function useLibrary() {
  const { library, query, setQuery, actions } = useApp()
  const [species, setSpecies] = useState(ANY.species)
  const [sex, setSex] = useState(ANY.sex)
  const [status, setStatus] = useState<StatusFilter>('all')
  const [statFilters, setStatFilters] = useState<StatFilter[]>([])
  const [sorts, setSorts] = useState<Sort[]>([])
  const ratings = useMemo(() => rate(library), [library])
  // As contagens de situação respeitam os outros filtros escolhidos
  const base = useMemo(() => {
    const words = plain(query).split(/\s+/).filter(Boolean)
    return library.filter(c => words.every(w => plain(`${c.name} ${c.species} ${c.owner} ${c.tribe}`).includes(w))
      && (species === ANY.species || c.species === species) && (sex === ANY.sex || c.sex === sex)
      && statFilters.every(f => levelOf(c, f.stat) >= f.min))
  }, [library, query, species, sex, statFilters])
  const groups = useMemo(() => {
    const value = (c: Creature, k: SortKey) => (k === 'level' ? c.level : k === 'potential' ? (ratings.get(c.id)!.potential ?? 0) : k === 'tops' ? ratings.get(c.id)!.tops.length : levelOf(c, k as StatId))
    const compare = (a: Creature, b: Creature) => {
      for (const { key, desc } of sorts) {
        const n = key === 'name' ? a.name.localeCompare(b.name, 'pt-BR') : value(a, key) - value(b, key)
        if (n) return desc ? -n : n
      }
      return 0
    }
    return [...Map.groupBy(base.filter(STATUS_FILTERS[status].test), c => c.species)]
      .sort((a, b) => a[0].localeCompare(b[0], 'pt-BR')).map(([name, list]) => [name, list.toSorted(compare)] as const)
  }, [base, status, sorts, ratings])
  /** Ordena por uma coluna. A escolhida antes vira o desempate. */
  const sortBy = (key: SortKey, flip = true) => {
    const now = sorts[0]?.key === key
    const next = now && !flip ? sorts : now ? [{ key, desc: !sorts[0].desc }, ...sorts.slice(1)] : [{ key, desc: key !== 'name' }, ...sorts.filter(s => s.key !== key)].slice(0, 2)
    setSorts(next)
    actions.say(`Ordenado por ${sortText(next)}.`)
  }
  return {
    groups, list: groups.flatMap(g => g[1]), ratings, sorts, sortBy, clearSort: () => setSorts([]),
    species, setSpecies, sex, setSex, status, setStatus, statFilters,
    /** Devolve a mensagem de erro, ou nada quando o filtro foi aplicado. */
    addStatFilter: (stat: StatId, text: string) => {
      const min = parseNum(text)
      if (!(Number.isInteger(min) && min >= 0)) return 'Informe um número inteiro'
      setStatFilters(l => [...l.filter(f => f.stat !== stat), { stat, min }])
    },
    removeStatFilter: (stat: StatId) => setStatFilters(l => l.filter(f => f.stat !== stat)),
    count: (f: StatusFilter) => base.filter(STATUS_FILTERS[f].test).length,
    options: (key: 'species' | 'sex') => [ANY[key], ...new Set(library.map(c => c[key]))],
    active: !!query || species !== ANY.species || sex !== ANY.sex || status !== 'all' || statFilters.length > 0,
    clear: () => { setQuery(''); setSpecies(ANY.species); setSex(ANY.sex); setStatus('all'); setStatFilters([]); document.getElementById('busca')?.focus() },
  }
}
export const recordText = (tops: StatId[]) => (tops.length ? listText(tops.map(statName)) : 'nenhum')
