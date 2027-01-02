import { createContext, useCallback, useContext, useEffect, useLayoutEffect, useMemo, useRef, useState, useSyncExternalStore, type ReactNode } from 'react'
import { toast } from 'sonner'
import {
  EXAMPLES, LEVEL_STATS, LIBRARY, STATS, fmt, listText, originName, parseNum, statName, topStat, wildTotal,
  type Creature, type ExampleId, type Levels, type Origin, type StatId,
} from './data'

export interface FieldError { id: string; msg: string }
export interface Draft {
  example?: ExampleId; file?: string
  species: string; level: string; origin: Origin; te: string; imprint: string; values: Record<StatId, string>
  name: string; sex: string; owner: string; tribe: string; mother: string; father: string; status: string; notes: string
  outcome?: 'ok' | 'multiplicadores' | 'digitacao'
  wrong?: { id: string; label: string }[]
  levels?: Levels; options?: Levels[]; option?: number; retried?: boolean
}
export interface Settings { game: 'ASA' | 'ASE'; server: string; theme: 'dark' | 'light' | 'auto'; size: 'normal' | 'grande' | 'maior' }
/** Colunas opcionais da tabela da Biblioteca. */
export const EXTRA_COLUMNS = [['mutation', 'Mutação'], ['generation', 'Geração'], ['max', 'Nível máximo'], ['cooldown', 'Cooldown'], ['colors', 'Cores'], ['owner', 'Dono'], ['status', 'Situação']] as const
export type ExtraColumn = (typeof EXTRA_COLUMNS)[number][0]
export type Mode = 'seguro' | 'sorte' | 'proxima'
export interface BreedingPrefs { species: string; mode: Mode; cryo: boolean; weights: Record<StatId, number> }
type Undo = { label: string; run: () => void } | null

const NO_VALUES = Object.fromEntries(STATS.map(s => [s[0], ''])) as Record<StatId, string>
const EMPTY: Draft = {
  species: '', level: '', origin: 'domada', te: '', imprint: '', values: NO_VALUES,
  name: '', sex: 'Não sei', owner: '', tribe: '', mother: '', father: '', status: 'Disponível', notes: '',
}
const NONE = 'Não informado'

function fromExample(id: ExampleId): Draft {
  const e = EXAMPLES[id]
  return {
    ...EMPTY, example: id, file: e.file, name: e.name, sex: e.sex, species: e.species, level: String(e.level), origin: e.origin,
    te: e.te?.toString() ?? '', imprint: e.imprint?.toString() ?? '',
    values: Object.fromEntries(STATS.map(([s]) => [s, fmt(e.values[s])])) as Record<StatId, string>,
  }
}
function solve(d: Draft, id: ExampleId, server: string): Draft {
  const e = EXAMPLES[id]
  return {
    ...d, example: id, levels: e.levels, options: e.options, option: undefined, retried: false, wrong: undefined,
    outcome: e.failsWith && server !== 'Servidor oficial' ? e.failsWith : 'ok',
  }
}
const hasData = (d: Draft | null) => !!d && (!!d.file || !!d.species || !!d.level || !!d.te || !!d.imprint || Object.values(d.values).some(Boolean))

// ---------- Rotas ----------
const subscribe = (f: () => void) => { addEventListener('hashchange', f); return () => removeEventListener('hashchange', f) }
export const usePath = () => useSyncExternalStore(subscribe, () => location.hash.slice(1) || '/adicionar')
export const go = (path: string) => { location.hash = path }
export const NAV = [
  ['/adicionar', 'Adicionar'], ['/biblioteca', 'Biblioteca'], ['/breeding', 'Breeding'],
  ['/acompanhamento', 'Acompanhamento'], ['/configuracoes', 'Configurações'],
] as const
export const STEPS = [['/adicionar', 'Origem'], ['/adicionar/dados', 'Dados'], ['/adicionar/resultado', 'Resultado'], ['/adicionar/salvar', 'Salvar']] as const
const TITLES: Record<string, string> = {
  '/adicionar': 'Adicionar criatura', '/adicionar/dados': 'Dados da criatura', '/adicionar/resultado': 'Resultado', '/adicionar/salvar': 'Salvar na biblioteca',
  '/biblioteca': 'Biblioteca', '/breeding': 'Breeding', '/acompanhamento': 'Acompanhamento', '/configuracoes': 'Configurações',
}

// ---------- Aviso com desfazer ----------
const TOAST_MS = 20_000
/** Fica 20 s na tela e a contagem para enquanto o aviso tem foco ou o ponteiro em cima. */
function undoToast(message: string, undo: () => void) {
  toast.dismiss()
  const id = toast.success(message, {
    duration: Infinity,
    description: 'Alt+T leva o teclado até este aviso.',
    action: { label: 'Desfazer', onClick: undo },
  })
  let left = TOAST_MS
  const timer = setInterval(() => {
    if (document.hidden || document.querySelector('[data-sonner-toaster]:is(:hover, :focus-within)')) return
    left -= 500
    if (left <= 0) { clearInterval(timer); toast.dismiss(id) }
  }, 500)
}

function useMinWidth(px: number) {
  const query = `(min-width: ${px}px)`
  return useSyncExternalStore(useCallback(f => { const m = matchMedia(query); m.addEventListener('change', f); return () => m.removeEventListener('change', f) }, [query]), () => matchMedia(query).matches)
}

function useStore() {
  const path = usePath()
  const [draft, setDraft] = useState<Draft | null>(null)
  const [library, setLibrary] = useState<Creature[]>(LIBRARY)
  const [settings, setSettings] = useState<Settings>({ game: 'ASA', server: 'Servidor personalizado', theme: 'light', size: 'normal' })
  const [selectedId, setSelectedId] = useState('Titã')
  const [query, setQuery] = useState('')
  const [columns, setColumns] = useState<ExtraColumn[]>([])
  const [breeding, setBreedingState] = useState<BreedingPrefs>({ species: 'Rex', mode: 'seguro', cryo: false, weights: Object.fromEntries(STATS.map(s => [s[0], 1])) as Record<StatId, number> })
  const setBreeding = (patch: Partial<BreedingPrefs>) => setBreedingState(b => ({ ...b, ...patch }))
  const [undo, setUndo] = useState<Undo>(null)
  const [live, setLive] = useState('')
  /** Ação que apagaria a criatura em andamento, à espera de confirmação. */
  const [pendingLoss, setPendingLoss] = useState<{ run: () => void } | null>(null)

  const say = useCallback((text: string) => { setLive(''); setTimeout(() => setLive(text), 50) }, [])
  const guard = (run: () => void) => { if (hasData(draft)) setPendingLoss({ run }); else run() }
  const pending = !!draft?.options && draft.option === undefined

  // Etapas sem os dados necessários voltam para a origem
  const allowed = path in TITLES
    && (path !== '/adicionar/resultado' || !!draft?.outcome)
    && (path !== '/adicionar/salvar' || (draft?.outcome === 'ok' && !pending))
  useLayoutEffect(() => { if (!allowed) location.replace('#/adicionar') }, [allowed])
  useEffect(() => { if (path === '/adicionar/dados' && !draft) setDraft(EMPTY) }, [path, draft])

  const first = useRef(true)
  useEffect(() => {
    document.title = `${TITLES[path] ?? 'Adicionar criatura'} – ARK Smart Breeding (protótipo 5)`
    if (first.current) { first.current = false; return }
    document.querySelector<HTMLElement>('main h1')?.focus({ preventScroll: true })
    scrollTo(0, 0)
  }, [path])

  useLayoutEffect(() => {
    const mq = matchMedia('(prefers-color-scheme: dark)')
    const apply = () => {
      const dark = settings.theme === 'dark' || (settings.theme === 'auto' && mq.matches)
      document.documentElement.classList.toggle('dark', dark)
      document.documentElement.dataset.size = settings.size
    }
    apply()
    mq.addEventListener('change', apply)
    return () => mq.removeEventListener('change', apply)
  }, [settings])

  const actions = {
    say,
    importar: (id: ExampleId) => guard(() => { setDraft(solve(fromExample(id), id, settings.server)); go('/adicionar/resultado') }),
    manual: () => guard(() => { setDraft(EMPTY); go('/adicionar/dados') }),
    preencher: () => { const e = fromExample('unico'); setDraft({ ...EMPTY, species: e.species, level: e.level, origin: e.origin, te: e.te, values: e.values }); say('Formulário preenchido com um exemplo.') },
    descartar: () => guard(() => { setDraft(null); go('/adicionar') }),
    confirmLoss: () => { pendingLoss?.run(); setPendingLoss(null) },
    cancelLoss: () => setPendingLoss(null),
    /** Mudou um dado de entrada: o resultado anterior deixa de valer. */
    editData: (patch: Partial<Draft>) => setDraft(d => ({ ...(d ?? EMPTY), ...patch, outcome: undefined })),
    editSave: (patch: Partial<Draft>) => setDraft(d => d && { ...d, ...patch }),
    choose: (option: number) => { setDraft(d => d && { ...d, option }); say('Níveis atualizados.') },
    tryOfficial: () => { setDraft(d => d && { ...d, outcome: 'ok', retried: true }); setTimeout(() => document.querySelector<HTMLElement>('main h1')?.focus(), 30) },

    submitData: (): FieldError[] => {
      const d = draft ?? EMPTY
      const errors: FieldError[] = []
      if (!d.species.trim()) errors.push({ id: 'species', msg: 'Informe a espécie' })
      const level = parseNum(d.level)
      if (!(Number.isInteger(level) && level > 0)) errors.push({ id: 'level', msg: 'Informe o nível com um número inteiro' })
      const percent = d.origin === 'domada' ? ['te', 'A eficácia', d.te] : d.origin === 'criada' ? ['imprint', 'O imprinting', d.imprint] : null
      if (percent?.[2].trim()) { const n = parseNum(percent[2]); if (!(n >= 0 && n <= 100)) errors.push({ id: percent[0], msg: `${percent[1]} deve ser um número de 0 a 100` }) }
      for (const [id] of STATS) if (!(parseNum(d.values[id]) >= 0)) errors.push({ id: 's-' + id, msg: `Informe um número em ${statName(id)}` })
      if (errors.length) return errors

      // Reconhece só os exemplos: compara com o mais parecido e aponta o que difere.
      const [id, wrong] = (Object.keys(EXAMPLES) as ExampleId[]).map(k => {
        const e = EXAMPLES[k]
        return [k, [
          ...(d.species.trim().toLowerCase() !== e.species.toLowerCase() ? [{ id: 'species', label: 'Espécie' }] : []),
          ...(level !== e.level ? [{ id: 'level', label: 'Nível total' }] : []),
          ...(d.origin !== e.origin ? [{ id: 'origin', label: 'Origem' }] : []),
          ...STATS.filter(([s]) => parseNum(d.values[s]) !== e.values[s]).map(([s]) => ({ id: 's-' + s, label: statName(s) })),
        ]] as const
      }).sort((a, b) => a[1].length - b[1].length)[0]
      setDraft(wrong.length
        ? { ...d, outcome: 'digitacao', wrong: [...wrong], options: undefined, option: undefined, levels: undefined, retried: false }
        : solve({ ...d, species: EXAMPLES[id].species }, id, settings.server))
      go('/adicionar/resultado')
      return []
    },

    save: (): FieldError[] => {
      if (!draft) return []
      const name = draft.name.trim()
      if (!name) return [{ id: 'name', msg: 'Informe um nome' }]
      const before = { ...draft, name }
      const c: Creature = {
        source: draft.example, id: crypto.randomUUID?.() ?? String(Date.now()), name, species: draft.species, sex: draft.sex, level: parseNum(draft.level), origin: draft.origin,
        status: draft.status, owner: draft.owner.trim(), tribe: draft.tribe.trim(), mother: draft.mother, father: draft.father, notes: draft.notes.trim(), levels: levelsOf(draft),
      }
      const run = () => {
        setLibrary(l => l.filter(x => x.id !== c.id)); setUndo(null); toast.dismiss()
        setDraft(current => (hasData(current) ? current : before))
        say(`${name} saiu da biblioteca.`)
        go(hasData(draftRef.current) ? '/biblioteca' : '/adicionar/salvar')
      }
      setLibrary(l => [c, ...l]); setSelectedId(c.id); setQuery(''); setDraft(null)
      setUndo({ label: `Desfazer: salvar ${name}`, run })
      undoToast(`${name} já está na biblioteca`, run)
      say(`${name} já está na biblioteca.`)
      go('/biblioteca')
      return []
    },

    remove: (id: string) => {
      const index = library.findIndex(c => c.id === id), c = library[index]
      if (!c) return
      const run = () => {
        setLibrary(l => (l.some(x => x.id === id) ? l : l.toSpliced(index, 0, c))); setUndo(null); toast.dismiss(); setSelectedId(id)
        say(`${c.name} voltou para a biblioteca.`)
        // Depois que o aviso sai da tela: ao fechar, o Sonner devolve o foco ao elemento anterior
        setTimeout(() => (document.getElementById('c-' + id) ?? document.querySelector<HTMLElement>('main h1'))?.focus(), 350)
      }
      setLibrary(l => l.filter(x => x.id !== id))
      setUndo({ label: `Desfazer: remover ${c.name}`, run })
      undoToast(`${c.name} saiu da biblioteca`, run)
    },

    setSetting: (patch: Partial<Settings>) => {
      setSettings(s => ({ ...s, ...patch }))
      if (!patch.server) return
      setDraft(d => {
        if (!d?.example || !d.outcome || d.retried || !EXAMPLES[d.example].failsWith) return d
        return solve(d, d.example, patch.server!)
      })
    },
  }

  const draftRef = useRef(draft)
  useEffect(() => { draftRef.current = draft }, [draft])

  const best = useMemo(() => {
    const same = library.filter(c => c.species === draft?.species)
    return Object.fromEntries(LEVEL_STATS.map(s => [s, Math.max(0, ...same.map(c => (c.levels[s] ? wildTotal(c.levels[s]!) : 0)))])) as Record<StatId, number>
  }, [library, draft?.species])

  // Painel ao lado da tabela só quando cabe, contando o tamanho do texto escolhido
  const scale = { normal: 1, grande: 1.125, maior: 1.25 }[settings.size]
  const wide = useMinWidth(1200 * scale), roomy = useMinWidth(1720 * scale)

  return { wide, roomy, columns, setColumns, breeding, setBreeding, path: allowed ? path : '/adicionar', draft, library, settings, selectedId, setSelectedId, query, setQuery, undo, live, pending, pendingLoss, best, inProgress: hasData(draft), actions }
}

export const levelsOf = (d: Draft): Levels => ({ ...d.levels, ...(d.option === undefined ? {} : d.options?.[d.option]) })
export const describe = (d: Draft) => `${d.species}, nível ${d.level}, ${originName(d.origin).toLowerCase()}`
export const parentOptions = (library: Creature[], sex: string, species: string) => [NONE, ...library.filter(c => c.sex === sex && c.species === species).map(c => c.name)]

type Store = ReturnType<typeof useStore>
const Ctx = createContext<Store>(null!)
export const useApp = () => useContext(Ctx)
export function AppProvider({ children }: { children: ReactNode }) {
  return <Ctx value={useStore()}>{children}</Ctx>
}

// ---------- Leitura do resultado ----------
export type State = 'acima' | 'igual' | 'abaixo' | 'pendente' | 'primeira'
export interface Row { id: StatId; name: string; value: string; wild: number; mutation: number; tamed: number; total: number; best: number; diff: number; state: State; text: string }

/** Uma linha por stat, já comparada com o melhor da mesma espécie na biblioteca. */
export function useRows(): Row[] {
  const { draft, best } = useApp()
  if (!draft) return []
  const levels = levelsOf(draft)
  return LEVEL_STATS.map(id => {
    const l = levels[id], b = best[id], total = l ? wildTotal(l) : 0, diff = total - b
    const state: State = !l ? 'pendente' : !b ? 'primeira' : diff > 0 ? 'acima' : diff === 0 ? 'igual' : 'abaixo'
    return {
      id, name: statName(id), value: fmt(parseNum(draft.values[id])) + (id === 'dano' ? '%' : ''),
      wild: l?.[0] ?? 0, tamed: l?.[1] ?? 0, mutation: l?.[2] ?? 0, total, best: b, diff, state,
      text: { pendente: 'Depende da sua escolha', primeira: 'Sem comparação', acima: `Recorde, ${diff} acima`, igual: 'Igual ao melhor', abaixo: `${-diff} abaixo do melhor` }[state],
    }
  })
}
export function useSummary(): ReactNode {
  const { draft, pending, best } = useApp()
  if (!draft || pending || draft.outcome !== 'ok') return null
  const levels = levelsOf(draft)
  const [top, n] = topStat(levels)
  const records = LEVEL_STATS.filter(s => best[s] && wildTotal(levels[s]!) > best[s]).map(statName)
  const alone = !Object.values(best).some(Boolean)
  return <>O ponto mais forte é <strong>{statName(top)}</strong>, com {n} níveis herdáveis. {alone
    ? `É a primeira criatura da espécie ${draft.species} na sua biblioteca.`
    : records.length ? <>Supera os {draft.species} da sua biblioteca em <strong>{listText(records)}</strong>.</> : `Nenhum stat supera os ${draft.species} da sua biblioteca.`}</>
}
export function useBudget() {
  const { draft } = useApp()
  const total = (draft ? parseNum(draft.level) : 1) - 1
  const levels = draft?.outcome === 'ok' ? Object.values(levelsOf(draft)) : []
  const wild = levels.reduce((n, l) => n + wildTotal(l!), 0), tamed = levels.reduce((n, l) => n + l![1], 0)
  return { total, wild, tamed, missing: total - wild - tamed }
}
