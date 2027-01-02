import { useMemo, useState } from 'react'
import { StarIcon } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { Card, CardContent } from '@/components/ui/card'
import { Checkbox } from '@/components/ui/checkbox'
import { Sheet, SheetContent, SheetDescription, SheetHeader, SheetTitle } from '@/components/ui/sheet'
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '@/components/ui/table'
import { MODES, MUTATION, WEIGHTS, suggest, type Pair, type PairStat } from '@/core/breeding'
import { LEVEL_STATS, SPECIES, listText, statName } from '@/core/data'
import { Choice, SelectField } from '@/core/parts'
import { useApp } from '@/core/store'
import { Alert, Fact, LinkButton, PageHead, Stats } from '@/ui-bits'

const percent = (n: number) => { const p = n * 100; return `${p.toLocaleString('pt-BR', { maximumFractionDigits: p < 10 ? 1 : 0 })}%` }
const names = (l: PairStat[]) => listText(l.map(s => statName(s.id)))

/** Explica a sugestão com os recordes que cada lado traz. */
function Why({ pair: p }: { pair: Pair }) {
  const by = (from: PairStat['from']) => p.records.filter(s => s.from === from), m = by('mãe'), f = by('pai'), both = by('os dois')
  if (!p.records.length) return <p>Este par não traz nenhum recorde. O ganho é só na média dos níveis.</p>
  return <ul className="list-disc space-y-1 pl-5">
    {m.length > 0 && <li><strong className="font-medium">{p.mother.name}</strong> traz o recorde de {names(m)}.</li>}
    {f.length > 0 && <li><strong className="font-medium">{p.father.name}</strong> traz o recorde de {names(f)}.</li>}
    {both.length > 0 && <li>Os dois têm o recorde de {names(both)}: herança garantida.</li>}
    {!p.joins && <li>Um dos pais já tem todos esses recordes, então o filhote não junta nada novo.</li>}
  </ul>
}
function PairDetails({ pair: p, rank }: { pair: Pair; rank: number }) {
  return <div className="grid gap-5">
    <div><h2 className="text-xl font-semibold tracking-tight [overflow-wrap:anywhere]">{p.mother.name} e {p.father.name}</h2><p className="text-muted-foreground">{rank}ª sugestão de {p.mother.species}</p></div>
    {[p.mother, p.father].filter(c => c.cooldown).map(c => <Alert key={c.id} tone="warn">{c.name} está em cooldown por mais {c.cooldown}.</Alert>)}
    <div><h3 className="mb-1 font-medium">Por que este par</h3><Why pair={p} /></div>
    <Table>
      <caption className="sr-only">Níveis dos pais e melhor nível possível no filhote</caption>
      <TableHeader><TableRow className="hover:bg-transparent"><TableHead scope="col" className="px-0">Stat</TableHead><TableHead scope="col" className="px-2 text-right">Mãe</TableHead><TableHead scope="col" className="px-2 text-right">Pai</TableHead><TableHead scope="col" className="px-0 text-right">Filhote</TableHead></TableRow></TableHeader>
      <TableBody>{p.stats.map(s => <TableRow key={s.id} className="hover:bg-transparent">
        <th scope="row" className="py-2.5 text-left font-normal">{statName(s.id)}</th>
        <TableCell className={'px-2 text-right tabular-nums ' + (s.mother < s.high ? 'text-muted-foreground' : 'font-medium')}>{s.mother}</TableCell>
        <TableCell className={'px-2 text-right tabular-nums ' + (s.father < s.high ? 'text-muted-foreground' : 'font-medium')}>{s.father}</TableCell>
        <TableCell className="px-0 text-right font-semibold tabular-nums"><span className="inline-flex items-center gap-1">{s.best && <StarIcon aria-hidden className="size-3.5 fill-current text-primary" />}{s.high}{s.best && <span className="sr-only"> (recorde)</span>}</span></TableCell>
      </TableRow>)}</TableBody>
    </Table>
    <ul className="divide-y">
      <Fact label="Nível do filhote">{p.min === p.max ? p.max : `${p.min} a ${p.max}`}</Fact>
      {p.records.length > 0 && <Fact label="Herdar todos os recordes">{percent(p.chance)}</Fact>}
      <Fact label="Ter alguma mutação">{percent(MUTATION)}</Fact>
    </ul>
    <p className="text-muted-foreground">Quando os pais têm níveis diferentes, o filhote tem 55% de chance de herdar o maior, em cada stat. Níveis de mutação dos pais não entram nesta conta.</p>
  </div>
}

export function Breeding() {
  const { library, breeding: b, setBreeding, wide, actions } = useApp()
  const { pairs, females, males, best, used, all, inCryo, noSex } = useMemo(() => suggest(library, b), [library, b])
  const [picked, setPicked] = useState(''), [sheet, setSheet] = useState(false)
  const at = Math.max(0, pairs.findIndex(p => p.id === picked)), pair = pairs[at]
  const owned = [...new Set([...SPECIES, ...library.map(c => c.species)])].filter(s => library.some(c => c.species === s) || s === b.species)
  const missing = !females.length && !males.length ? 'uma fêmea e um macho disponíveis' : !females.length ? 'uma fêmea disponível' : 'um macho disponível'
  const cryoHelps = !pairs.length && !b.cryo && inCryo.length > 0 && suggest(library, { ...b, cryo: true }).pairs.length > 0
  const nothingToJoin = b.mode === 'seguro' && pairs.length > 0 && !pairs.some(p => p.joins)
  const focusTitle = () => setTimeout(() => document.getElementById('pares')?.focus(), 30)
  return <>
    <PageHead title="Breeding" lead="Os pares com mais chance de melhorar sua linhagem, e o motivo de cada um." />
    <Card><CardContent className="grid gap-5 md:px-6 md:py-2">
      <div className="flex flex-wrap items-end gap-3">
        <SelectField id="b-especie" className="flex-1 basis-52 md:max-w-72" label="Espécie" options={owned} value={b.species} onChange={species => { setBreeding({ species }); setPicked('') }} />
        <label className="option"><Checkbox checked={b.cryo} onCheckedChange={cryo => setBreeding({ cryo })} />Incluir criaturas em criopod</label>
      </div>
      <Choice id="b-modo" label="Objetivo" value={b.mode} options={MODES} onChange={mode => { setBreeding({ mode }); setPicked('') }} className="option-choice" />
      <details><summary className="flex min-h-11 items-center font-medium underline underline-offset-4">Prioridade dos stats</summary>
        <p className="field-hint mb-3">Stats ignorados não contam na ordem das sugestões.</p>
        <div className="grid grid-cols-[repeat(auto-fill,minmax(min(100%,10rem),1fr))] gap-4">{LEVEL_STATS.map(s => <SelectField key={s} id={'b-' + s} label={statName(s)} options={WEIGHTS.map(w => w[0])} value={WEIGHTS.find(w => w[1] === b.weights[s])![0]} onChange={v => setBreeding({ weights: { ...b.weights, [s]: WEIGHTS.find(w => w[0] === v)![1] } })} />)}</div>
      </details>
    </CardContent></Card>
    {pairs.length > 0 && <Stats items={[
      ['Melhor filhote possível', 1 + LEVEL_STATS.reduce((n, s) => n + best[s], 0), 'Nível com todos os recordes'],
      ['Pares possíveis', pairs.length, `${females.length} ${females.length === 1 ? 'fêmea' : 'fêmeas'} e ${males.length} ${males.length === 1 ? 'macho' : 'machos'}`],
      ['Recordes no 1º par', `${pairs[0].records.length} de ${used.length}`, names(pairs[0].records) || 'Nenhum'],
    ]} />}
    <p role="status" className="sr-only">{pairs.length ? `${pairs.length} pares. Primeira sugestão: ${pairs[0].mother.name} e ${pairs[0].father.name}.` : 'Nenhum par possível.'}</p>
    {!used.length ? <Card><CardContent className="grid justify-items-center gap-3 py-12 text-center"><h2 className="text-lg font-semibold">Todos os stats estão ignorados</h2><p className="text-muted-foreground">Dê prioridade a pelo menos um para ordenar os pares.</p><Button onClick={() => { setBreeding({ weights: Object.fromEntries(Object.keys(b.weights).map(k => [k, 1])) as typeof b.weights }); focusTitle() }}>Voltar todos ao normal</Button></CardContent></Card>
      : !pairs.length ? <Card><CardContent className="grid justify-items-center gap-3 py-12 text-center">
        <h2 className="text-lg font-semibold">Nenhum par possível de {b.species}</h2>
        <p className="text-muted-foreground">Falta {missing}.{cryoHelps && ` ${listText(inCryo.map(c => c.name))} em criopod ${inCryo.length === 1 ? 'pode' : 'podem'} completar o par.`}{noSex.length > 0 && ` Informe o sexo de ${listText(noSex.map(c => c.name))} para incluir.`}{!all.length && ' Você ainda não tem esta espécie na biblioteca.'}</p>
        {cryoHelps ? <Button onClick={() => { setBreeding({ cryo: true }); actions.say('Criaturas em criopod incluídas.'); focusTitle() }}>Incluir criopod</Button> : <LinkButton variant="default" href="/adicionar">Adicionar criatura</LinkButton>}
      </CardContent></Card>
        : <div className={'grid items-start gap-6 ' + (wide ? 'grid-cols-[minmax(0,1fr)_24rem]' : 'grid-cols-[minmax(0,1fr)]')}>
          <Card className="gap-0 py-0">
            <div className="border-b px-4 py-3"><h2 id="pares" tabIndex={-1} className="text-lg font-semibold outline-none">Pares sugeridos</h2></div>
            {nothingToJoin && <div className="grid gap-3 border-b p-4"><Alert tone="warn">Nenhum par junta recordes diferentes. Para este caso, “Melhor próxima geração” ajuda mais.</Alert><div><Button variant="outline" onClick={() => { setBreeding({ mode: 'proxima' }); setPicked(''); focusTitle() }}>Mudar o objetivo</Button></div></div>}
            <div className="@container"><Table>
              <caption className="sr-only">Pares em ordem de sugestão</caption>
              <TableHeader><TableRow className="hover:bg-transparent"><TableHead scope="col" className="pl-4">Fêmea e macho</TableHead><TableHead scope="col" className="hidden @lg:table-cell">Recordes que traz</TableHead><TableHead scope="col" className="hidden text-right @2xl:table-cell">Nível até</TableHead><TableHead scope="col" className="pr-4 text-right whitespace-normal">Chance de todos</TableHead></TableRow></TableHeader>
              <TableBody>{pairs.map((p, i) => <TableRow key={p.id} data-state={wide && i === at ? 'selected' : undefined} className="relative cursor-pointer">
                <TableCell className="py-3 pl-4 whitespace-normal"><div className="flex items-center gap-3"><span aria-hidden="true" className="flex size-10 shrink-0 items-center justify-center rounded-lg bg-muted font-medium tabular-nums text-muted-foreground in-data-[state=selected]:bg-background">{i + 1}</span>
                  <div className="min-w-0"><button type="button" id={'p-' + p.id} aria-pressed={wide ? i === at : undefined} aria-haspopup={wide ? undefined : 'dialog'} className="row-button text-left font-medium [overflow-wrap:anywhere]" onClick={() => { setPicked(p.id); if (!wide) setSheet(true) }}>{p.mother.name} e {p.father.name}</button>
                    <p className="text-muted-foreground @lg:hidden">{names(p.records) || 'Nenhum recorde'}</p>{(p.mother.cooldown || p.father.cooldown) && <p className="text-muted-foreground">Em cooldown</p>}</div></div></TableCell>
                <TableCell className="hidden whitespace-normal @lg:table-cell"><span className="font-medium tabular-nums">{p.records.length} de {used.length}</span><span className="block text-muted-foreground">{names(p.records) || 'Nenhum'}</span></TableCell>
                <TableCell className="hidden text-right tabular-nums @2xl:table-cell">{p.max}</TableCell>
                <TableCell className="pr-4 text-right font-medium tabular-nums">{p.records.length ? percent(p.chance) : '–'}</TableCell>
              </TableRow>)}</TableBody>
            </Table></div>
            <p className="border-t px-4 py-3 text-muted-foreground">“Chance de todos” é a de o filhote herdar juntos os recordes que o par traz. Aqui, os recordes contam só as criaturas {b.cryo ? 'disponíveis e em criopod' : 'disponíveis'}.</p>
          </Card>
          {wide && <aside aria-label="Detalhes do par" className="sticky top-6"><Card><CardContent><PairDetails pair={pair} rank={at + 1} /></CardContent></Card></aside>}
        </div>}
    <Sheet open={sheet && !wide && !!pair} onOpenChange={setSheet}>
      {pair && <SheetContent finalFocus={() => document.getElementById('p-' + pair.id)}>
        <SheetHeader className="pr-16"><SheetTitle>Detalhes do par</SheetTitle><SheetDescription className="sr-only">{pair.mother.name} e {pair.father.name}</SheetDescription></SheetHeader>
        <div className="px-4 pb-8"><PairDetails pair={pair} rank={at + 1} /></div>
      </SheetContent>}
    </Sheet>
  </>
}
