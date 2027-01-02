import { useState, type CSSProperties, type ReactNode } from 'react'
import { ArrowDownIcon, ArrowUpIcon, Columns3Icon, HeartHandshakeIcon, ListFilterIcon, PlusIcon, StarIcon, Undo2Icon, XIcon } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { Card, CardContent } from '@/components/ui/card'
import { Checkbox } from '@/components/ui/checkbox'
import { Input } from '@/components/ui/input'
import { Popover, PopoverContent, PopoverTitle, PopoverTrigger } from '@/components/ui/popover'
import { Separator } from '@/components/ui/separator'
import { Sheet, SheetContent, SheetDescription, SheetHeader, SheetTitle } from '@/components/ui/sheet'
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '@/components/ui/table'
import { COLORS, LEVEL_STATS, fmt, listText, originName, statName, type Creature, type StatId } from '@/core/data'
import { STATUS_FILTERS, levelOf, rate, recordText, sortText, useLibrary, type SortKey, type StatusFilter } from '@/core/library'
import { SelectField } from '@/core/parts'
import { EXTRA_COLUMNS, go, useApp, type ExtraColumn } from '@/core/store'
import { Alert, CreatureIcon, Fact, LinkButton, PageHead, Stats, StatusTag, Tag } from '@/ui-bits'

/** Quanto maior o nível, mais forte o fundo. O número continua sendo a informação. */
const heat = (n: number) => ({ '--heat': `${Math.round(Math.min(1, Math.max(0, (n - 25) / 20)) * 34)}%` }) as CSSProperties
export function Level({ n, best }: { n: number; best: boolean }) {
  return <span className="heat" data-best={best || undefined} style={heat(n)}>{best && <StarIcon aria-hidden className="size-3.5 shrink-0 fill-current" />}{n}{best && <span className="sr-only"> (recorde)</span>}</span>
}
function Swatches({ colors }: { colors?: number[] }) {
  if (!colors) return <>–</>
  return <span className="inline-flex gap-1">{colors.map((id, i) => <span key={i} title={`Região ${i}: ${COLORS[id][0]}`} className="size-5 rounded-sm border border-input" style={{ background: COLORS[id][1] }}><span className="sr-only">{COLORS[id][0]}{i < colors.length - 1 && ', '}</span></span>)}</span>
}
const EXTRA: Record<ExtraColumn, (c: Creature) => ReactNode> = {
  mutation: c => LEVEL_STATS.reduce((n, s) => n + (c.levels[s]?.[2] ?? 0), 0),
  generation: c => c.generation ?? 0,
  max: c => fmt(1 + LEVEL_STATS.reduce((n, s) => n + levelOf(c, s), 0) + 88),
  cooldown: c => c.cooldown ?? '–',
  colors: c => <Swatches colors={c.colors} />,
  owner: c => c.owner || '–',
  status: c => <StatusTag status={c.status} />,
}

function Details({ creature: c, onRemove }: { creature: Creature; onRemove: () => void }) {
  const { library, setBreeding } = useApp()
  const { tops, potential } = rate(library).get(c.id)!
  const facts = [['Origem', originName(c.origin)], ['Dono', c.owner], ['Tribo', c.tribe], ['Mãe', c.mother], ['Pai', c.father], ['Cooldown', c.cooldown]].filter((x): x is string[] => !!x[1] && !x[1].startsWith('Não inform'))
  const out = c.status === 'Morta' || c.status === 'Indisponível'
  return <div className="grid gap-5">
    <div className="flex items-start gap-3"><CreatureIcon sex={c.sex} className="size-12" />
      <div className="min-w-0"><h2 className="text-xl font-semibold tracking-tight [overflow-wrap:anywhere]">{c.name}</h2><p className="text-muted-foreground">{c.species}, {c.sex.toLowerCase()}, nível {fmt(c.level)}</p></div></div>
    {out ? <Alert tone="warn">{c.status}: não entra nas sugestões de pares.</Alert> : <div><StatusTag status={c.status} /></div>}
    {!out && (c.sex === 'Fêmea' || c.sex === 'Macho') && <Button className="w-full" onClick={() => { setBreeding({ species: c.species, ...(c.status === 'Em criopod' && { cryo: true }) }); go('/breeding') }}><HeartHandshakeIcon aria-hidden />Ver pares de {c.species}</Button>}
    <div><h3 className="font-medium">Níveis herdáveis</h3>
      <ul className="divide-y">{LEVEL_STATS.map(s => <li key={s} className="flex min-h-11 items-center gap-3 py-1.5"><span>{statName(s)}</span>{tops.includes(s) && <Tag tone="good" icon={StarIcon}>Recorde</Tag>}<span className="ml-auto text-lg font-semibold tabular-nums">{levelOf(c, s)}</span></li>)}{potential !== undefined && <Fact label="Potencial">{potential}%</Fact>}</ul></div>
    <Separator />
    <ul className="divide-y">{facts.map(([k, v]) => <Fact key={k} label={k}>{v}</Fact>)}{c.colors && <Fact label="Cores"><Swatches colors={c.colors} /></Fact>}</ul>
    {c.notes && <div><h3 className="font-medium">Anotações</h3><p className="mt-1 [overflow-wrap:anywhere]">{c.notes}</p></div>}
    <Button variant="destructive" className="w-full" onClick={onRemove}>Remover da biblioteca</Button>
  </div>
}

function StatFilterButton({ add }: { add: (stat: StatId, text: string) => string | undefined }) {
  const [open, setOpen] = useState(false), [stat, setStat] = useState('Vida'), [min, setMin] = useState(''), [error, setError] = useState<string>()
  return <Popover open={open} onOpenChange={o => { setOpen(o); setError(undefined) }}>
    <PopoverTrigger render={<Button variant="outline" />}><ListFilterIcon aria-hidden />Filtrar por stat</PopoverTrigger>
    <PopoverContent align="start" className="w-72 p-4 text-base">
      <PopoverTitle>Mostrar só níveis altos</PopoverTitle>
      <form noValidate className="grid gap-4" onSubmit={e => {
        e.preventDefault(); const msg = add(LEVEL_STATS.find(s => statName(s) === stat)!, min)
        setError(msg); if (msg) document.getElementById('f-min')?.focus(); else { setMin(''); setOpen(false) }
      }}>
        <SelectField id="f-stat" label="Stat" options={LEVEL_STATS.map(statName)} value={stat} onChange={setStat} />
        <div className="field"><label className="field-label" htmlFor="f-min">Nível mínimo</label>
          <Input id="f-min" inputMode="numeric" autoComplete="off" value={min} onChange={e => setMin(e.target.value)} aria-invalid={!!error} aria-describedby={error ? 'f-min-e' : undefined} />
          {error && <p id="f-min-e" className="field-error">{error}</p>}</div>
        <Button type="submit">Aplicar filtro</Button>
      </form>
    </PopoverContent>
  </Popover>
}
function ColumnsButton() {
  const { columns, setColumns } = useApp()
  return <Popover>
    <PopoverTrigger render={<Button variant="outline" />}><Columns3Icon aria-hidden />Colunas{columns.length > 0 && <span className="tabular-nums">{columns.length}<span className="sr-only"> extras</span></span>}</PopoverTrigger>
    <PopoverContent align="end" className="w-64 gap-1 p-2 text-base">
      <PopoverTitle className="px-2 pt-2">Mostrar também</PopoverTitle>
      {EXTRA_COLUMNS.map(([id, label]) => <label key={id} className="flex min-h-11 cursor-pointer items-center gap-3 rounded-md px-2 hover:bg-muted"><Checkbox checked={columns.includes(id)} onCheckedChange={on => setColumns(l => EXTRA_COLUMNS.map(x => x[0]).filter(x => (x === id ? on : l.includes(x))))} />{label}</label>)}
    </PopoverContent>
  </Popover>
}

const FULL = 'hidden @min-[62rem]:table-cell '
export function Library() {
  const { library, roomy, undo, selectedId, setSelectedId, query, columns, actions } = useApp()
  const lib = useLibrary()
  const [sheet, setSheet] = useState(false)
  /** Stat mostrado quando a tela não comporta todos. */
  const [focus, setFocus] = useState<StatId>('vida')
  const selected = library.find(c => c.id === selectedId) ?? lib.list[0] ?? library[0]
  const species = new Set(library.map(c => c.species)), names = (f: StatusFilter) => { const n = library.filter(STATUS_FILTERS[f].test).map(c => c.name); return n.length > 3 ? `${n.slice(0, 2).join(', ')} e mais ${n.length - 2}` : listText(n) || 'Nenhuma' }
  const open = (id: string) => { setSelectedId(id); if (!roomy) setSheet(true) }
  const remove = () => {
    const i = lib.list.findIndex(c => c.id === selected.id), next = lib.list[i + 1] ?? lib.list[i - 1]
    setSheet(false); actions.remove(selected.id)
    if (next) setSelectedId(next.id)
    if (roomy) setTimeout(() => (document.getElementById('c-' + next?.id) ?? document.querySelector<HTMLElement>('main h1'))?.focus(), 50)
  }
  const statClass = (s: StatId) => (s === focus ? '' : FULL)
  const head = (id: SortKey, label: string, className = '') => {
    const at = lib.sorts.findIndex(s => s.key === id), sort = lib.sorts[at], Icon = sort?.desc ? ArrowDownIcon : ArrowUpIcon
    return <TableHead key={id} scope="col" className={'px-2 ' + className} aria-sort={at === 0 ? (sort.desc ? 'descending' : 'ascending') : undefined}>
      <button type="button" id={'o-' + id} className="inline-flex min-h-11 min-w-11 items-center justify-center gap-1 rounded-md underline decoration-dotted underline-offset-4" onClick={() => lib.sortBy(id)}>{label}{sort && <Icon aria-hidden className={'size-4 shrink-0 ' + (at ? 'text-muted-foreground' : 'text-primary')} />}</button></TableHead>
  }
  return <>
    <PageHead title="Biblioteca" lead={`${library.length} criaturas de ${species.size} espécies`}>
      {undo && <Button variant="outline" onClick={undo.run}><Undo2Icon aria-hidden />{undo.label}</Button>}
      <LinkButton variant="default" href="/adicionar"><PlusIcon aria-hidden />Adicionar criatura</LinkButton>
    </PageHead>
    <Stats items={[['Disponíveis', library.filter(STATUS_FILTERS.free.test).length, names('free')], ['Em criopod', library.filter(STATUS_FILTERS.cryo.test).length, names('cryo')], ['Fora de uso', library.filter(STATUS_FILTERS.out.test).length, names('out')], ['Fêmeas e machos', `${library.filter(c => c.sex === 'Fêmea').length} e ${library.filter(c => c.sex === 'Macho').length}`, 'Para formar pares']]} />
    <div className={'grid items-start gap-6 ' + (roomy ? 'grid-cols-[minmax(0,1fr)_22.5rem]' : 'grid-cols-[minmax(0,1fr)]')}>
      <Card className="@container gap-0 py-0">
        <div className="grid gap-3 border-b p-3">
          <div role="group" aria-label="Filtrar por situação" className="flex flex-wrap gap-1">{(Object.keys(STATUS_FILTERS) as StatusFilter[]).map(f => (
            <Button key={f} variant={lib.status === f ? 'secondary' : 'ghost'} aria-pressed={lib.status === f} className={'px-3 ' + (lib.status === f ? '' : 'text-muted-foreground')} onClick={() => lib.setStatus(f)}>{STATUS_FILTERS[f].label} <span className="tabular-nums">{lib.count(f)}</span></Button>
          ))}</div>
          <div className="flex flex-wrap items-end gap-3">
            <SelectField id="f-especie" className="flex-1 basis-44 @3xl:max-w-60" label="Espécie" options={lib.options('species')} value={lib.species} onChange={lib.setSpecies} />
            <SelectField id="f-sexo" className="flex-1 basis-44 @3xl:max-w-60" label="Sexo" options={lib.options('sex')} value={lib.sex} onChange={lib.setSex} />
            <div className="flex-1 basis-44 @min-[62rem]:hidden"><SelectField id="f-comparar" label="Stat para comparar" options={LEVEL_STATS.map(statName)} value={statName(focus)} onChange={v => { const s = LEVEL_STATS.find(x => statName(x) === v)!; setFocus(s); lib.sortBy(s, false) }} /></div>
            <StatFilterButton add={lib.addStatFilter} />
            <div className="ml-auto hidden @min-[62rem]:block"><ColumnsButton /></div>
          </div>
          {lib.statFilters.length > 0 && <ul aria-label="Filtros de stat" className="flex flex-wrap gap-2">{lib.statFilters.map(f => <li key={f.stat}><Button variant="secondary" onClick={() => { lib.removeStatFilter(f.stat); document.getElementById('busca')?.focus() }}><span className="sr-only">Remover filtro: </span>{statName(f.stat)} {f.min} ou mais<XIcon aria-hidden /></Button></li>)}</ul>}
        </div>
        <CardContent className="px-0">
          <p role="status" className="sr-only">{lib.active ? `${lib.list.length} de ${library.length} criaturas` : ''}</p>
          {lib.list.length ? <>
            {lib.sorts.length > 0 && <div className="flex flex-wrap items-center gap-x-3 border-b px-4 py-1"><p>Ordem: {sortText(lib.sorts)}</p><Button variant="ghost" className="text-muted-foreground" onClick={() => { lib.clearSort(); document.getElementById('o-name')?.focus() }}>Limpar ordem</Button></div>}
            <div className="lib-scroll" role="region" aria-label="Tabela de criaturas" tabIndex={columns.length ? 0 : undefined}><Table>
              <caption className="sr-only">Criaturas da biblioteca, agrupadas por espécie</caption>
              <TableHeader><TableRow className="hover:bg-transparent">
                {head('name', 'Criatura', 'pin pl-4')}{head('level', 'Nível', 'text-right')}
                {LEVEL_STATS.map(s => head(s, statName(s), 'text-right ' + statClass(s)))}
                {head('potential', 'Potencial', 'hidden text-right @2xl:table-cell')}{head('tops', 'Recordes', FULL + 'pr-4 text-right')}
                {EXTRA_COLUMNS.filter(x => columns.includes(x[0])).map(([id, label]) => <TableHead key={id} scope="col" className={FULL}>{label}</TableHead>)}
              </TableRow></TableHeader>
              {lib.groups.map(([name, list]) => <TableBody key={name}>
                <TableRow className="bg-muted/50 hover:bg-muted/50"><th scope="rowgroup" colSpan={3} className="px-4 py-2 text-left font-medium">{name} <span className="font-normal text-muted-foreground tabular-nums">{list.length}</span></th><td colSpan={7 + columns.length} className={FULL} /></TableRow>
                {list.map(c => { const { tops, potential } = lib.ratings.get(c.id)!, on = c.id === selected.id; return (
                  <TableRow key={c.id} data-creature data-state={on && roomy ? 'selected' : undefined} className="lib-row cursor-pointer" onClick={() => open(c.id)}>
                    <TableCell className="pin py-2 pl-4 whitespace-normal"><div className="flex items-center gap-3"><CreatureIcon sex={c.sex} className="max-sm:hidden" />
                      <div className="min-w-0"><button type="button" id={'c-' + c.id} aria-pressed={roomy ? on : undefined} aria-haspopup={roomy ? undefined : 'dialog'} className="text-left font-medium [overflow-wrap:anywhere]">{c.name}</button><p className="text-muted-foreground">{c.sex}{c.status !== 'Disponível' && `, ${c.status.toLowerCase()}`}</p></div></div></TableCell>
                    <TableCell className="px-2 text-right tabular-nums">{fmt(c.level)}</TableCell>
                    {LEVEL_STATS.map(s => <TableCell key={s} className={'px-1 text-right ' + statClass(s)}><Level n={levelOf(c, s)} best={tops.includes(s)} /></TableCell>)}
                    <TableCell className="hidden px-2 text-right tabular-nums @2xl:table-cell">{potential === undefined ? '–' : potential + '%'}</TableCell>
                    <TableCell className={FULL + 'pr-4 pl-2 text-right tabular-nums'}><span title={recordText(tops)}>{potential === undefined ? '–' : tops.length}</span></TableCell>
                    {EXTRA_COLUMNS.filter(x => columns.includes(x[0])).map(([id]) => <TableCell key={id} className={FULL + 'tabular-nums'}>{EXTRA[id](c)}</TableCell>)}
                  </TableRow>) })}
              </TableBody>)}
            </Table></div>
          </> : <div className="grid justify-items-center gap-3 px-4 py-14 text-center">
            <h2 className="text-lg font-semibold">{library.length ? 'Nenhuma criatura encontrada' : 'Sua biblioteca está vazia'}</h2>
            <p className="text-muted-foreground [overflow-wrap:anywhere]">{!library.length ? 'Adicione uma criatura para começar.' : query ? `Nada corresponde a “${query}” com estes filtros.` : 'Nenhuma criatura combina com estes filtros.'}</p>
          </div>}
          {lib.active && <div className="border-t p-3"><Button variant="outline" onClick={lib.clear}>Limpar busca e filtros</Button></div>}
          {lib.list.length > 0 && <details className="border-t px-4 py-2"><summary className="flex min-h-11 items-center font-medium underline underline-offset-4">Como ler a tabela</summary>
            <ul className="list-disc space-y-1 pb-3 pl-5"><li>Os números são níveis herdáveis: selvagens mais mutações. Fundo mais forte indica nível mais alto.</li><li>A estrela marca o recorde da espécie na sua biblioteca.</li><li><strong className="font-medium">Potencial</strong> compara a soma dos níveis com a soma dos recordes da espécie. 100% seria ter todos. Só aparece quando há mais de uma criatura da espécie.</li><li>Clique em um título para ordenar. A ordem anterior vira o desempate.</li></ul></details>}
        </CardContent>
      </Card>
      {roomy && selected && <aside aria-label="Detalhes da criatura" className="sticky top-6"><Card><CardContent><Details creature={selected} onRemove={remove} /></CardContent></Card></aside>}
    </div>
    <Sheet open={sheet && !roomy} onOpenChange={setSheet}>
      {selected && <SheetContent finalFocus={() => document.getElementById('c-' + selected.id) ?? document.querySelector<HTMLElement>('main h1')}>
        <SheetHeader className="pr-16"><SheetTitle>Detalhes da criatura</SheetTitle><SheetDescription className="sr-only">{selected.name}, {selected.species}</SheetDescription></SheetHeader>
        <div className="px-4 pb-8"><Details creature={selected} onRemove={remove} /></div>
      </SheetContent>}
    </Sheet>
  </>
}
