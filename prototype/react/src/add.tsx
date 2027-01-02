import { useState, type ReactNode } from 'react'
import { ChevronRightIcon, CircleCheckIcon, FileUpIcon, KeyboardIcon, PencilIcon } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { Card, CardContent } from '@/components/ui/card'
import { Separator } from '@/components/ui/separator'
import { Table, TableBody, TableCell, TableHead, TableHeader, TableRow } from '@/components/ui/table'
import { EXAMPLES, listText, statName, topStat, type ExampleId } from '@/core/data'
import { ChoiceWarning, DataForm, LevelsHelp, OptionChoice, SaveForm, focusField, useContinue } from '@/core/parts'
import { STEPS, describe, go, levelsOf, useApp, useBudget, useRows } from '@/core/store'
import { Alert, CompareTag, CreatureIcon, Fact, LinkButton, PageHead, Stats, Tag } from '@/ui-bits'

/** Cartão principal, com as etapas no topo, e o painel da criatura ao lado. */
function Flow({ children, aside, flush, asideFirst }: { children: ReactNode; aside: ReactNode; flush?: boolean; /** Em telas estreitas, mostra o resumo e a ação antes da tabela. */ asideFirst?: boolean }) {
  const { path, wide } = useApp()
  const now = STEPS.findIndex(s => s[0] === path)
  const panel = <aside key="resumo" aria-label="Resumo da criatura" className={wide ? 'sticky top-6' : ''}><Card><CardContent className="grid gap-5">{aside}</CardContent></Card></aside>
  return (
    <div className={'grid items-start gap-6 ' + (wide ? 'grid-cols-[minmax(0,1fr)_22.5rem]' : 'grid-cols-[minmax(0,1fr)]')}>
      {asideFirst && !wide && panel}
      <Card className="gap-0 py-0">
        <nav aria-label="Etapas"><ol className="flex flex-wrap gap-1 border-b px-3 py-3">{STEPS.map(([href, label], i) => {
          const cls = 'flex min-h-11 items-center gap-2 rounded-lg px-3'
          return <li key={href} aria-current={i === now ? 'step' : undefined}>
            {i < now ? <a href={'#' + href} className={cls + ' hover:bg-muted'}><CircleCheckIcon aria-hidden className="size-4 text-primary" />{label}</a>
              : <span className={cls + (i === now ? ' bg-muted font-medium' : ' text-muted-foreground')}><span aria-hidden="true" className="tabular-nums">{i + 1}</span>{label}</span>}
          </li>
        })}</ol></nav>
        <CardContent className={flush ? 'px-0' : 'p-4 md:p-6'}>{children}</CardContent>
      </Card>
      {!(asideFirst && !wide) && panel}
    </div>
  )
}
function Summary({ children }: { children: ReactNode }) {
  const { draft: d, actions } = useApp()
  if (!d) return null
  return <>
    <div className="flex items-start gap-3"><CreatureIcon sex={d.sex} className="size-12" />
      <div className="min-w-0"><h2 className="text-xl font-semibold tracking-tight [overflow-wrap:anywhere]">{d.name || d.species || 'Nova criatura'}</h2>
        <p className="text-muted-foreground">{d.species && d.level ? describe(d) : 'Ainda sem dados'}</p></div></div>
    {children}
    <Button variant="ghost" className="w-full text-muted-foreground" onClick={actions.descartar}>Descartar</Button>
  </>
}
function Budget() {
  const b = useBudget()
  return <><Separator /><div><h3 className="font-medium">Níveis explicados</h3><ul className="divide-y"><Fact label="Total">{b.total - b.missing} de {b.total}</Fact><Fact label="Herdáveis">{b.wild}</Fact><Fact label="Domados">{b.tamed}</Fact>{b.missing > 0 && <Fact label="Sem definição">{b.missing}</Fact>}</ul></div></>
}

export function Origin() {
  const { draft, inProgress, library, actions } = useApp()
  const [msg, setMsg] = useState(false)
  return <>
    <PageHead title="Adicionar criatura" lead="Escolha um arquivo exportado pelo jogo para ver os níveis na hora."><Button onClick={actions.manual}><KeyboardIcon aria-hidden />Digitar valores</Button></PageHead>
    <Flow flush aside={inProgress ? <Summary><Alert tone="warn">Ainda não foi salva na biblioteca.</Alert><LinkButton variant="default" className="w-full" href={draft!.outcome ? '/adicionar/resultado' : '/adicionar/dados'}>Continuar</LinkButton></Summary> : <>
      <div><h2 className="text-lg font-semibold">Como exportar</h2><p className="mt-1 text-muted-foreground">No jogo, abra o inventário da criatura e escolha “Export”. O arquivo aparece na lista.</p></div>
      <Separator />
      <div><h2 className="font-medium">Não está na lista?</h2><p className="mt-1 mb-3 text-muted-foreground">Abra um arquivo salvo em outra pasta.</p>
        <Button variant="outline" className="w-full" onClick={() => setMsg(true)}><FileUpIcon aria-hidden />Escolher outro arquivo</Button>
        <p role="status" className={msg ? 'mt-2' : 'sr-only'}>{msg && 'Neste protótipo, use um dos três arquivos da lista.'}</p></div>
    </>}>
      <div className="@container"><Table>
        <caption className="sr-only">Arquivos exportados recentemente</caption>
        <TableHeader><TableRow className="hover:bg-transparent"><TableHead scope="col" className="pl-4">Criatura</TableHead><TableHead scope="col" className="hidden text-right @lg:table-cell">Nível</TableHead><TableHead scope="col" className="hidden @xl:table-cell">Exportado</TableHead><TableHead scope="col" className="hidden @md:table-cell">Situação</TableHead><TableHead className="w-12"><span className="sr-only">Abrir</span></TableHead></TableRow></TableHeader>
        <TableBody>{(Object.keys(EXAMPLES) as ExampleId[]).map(id => {
          const e = EXAMPLES[id]
          const state = library.some(c => c.source === id) ? <Tag tone="quiet" icon={CircleCheckIcon}>Já salva</Tag> : draft?.example === id && draft.file ? <Tag tone="warn" icon={PencilIcon}>Em andamento</Tag> : <Tag tone="plain" icon={FileUpIcon}>Nova</Tag>
          return <TableRow key={id} className="relative cursor-pointer">
            <TableCell className="py-3 pl-4 whitespace-normal"><div className="flex items-center gap-3"><CreatureIcon sex={e.sex} />
              <div className="min-w-0"><button type="button" className="row-button text-left font-medium" onClick={() => actions.importar(id)}><span className="sr-only">Importar </span>{e.name}</button>
                <p className="text-muted-foreground">{e.species}, {e.sex.toLowerCase()}<span className="@lg:hidden">, nível {e.level}</span></p><div className="mt-1 @md:hidden">{state}</div></div></div></TableCell>
            <TableCell className="hidden text-right tabular-nums @lg:table-cell">{e.level}</TableCell>
            <TableCell className="hidden text-muted-foreground @xl:table-cell">{e.when}</TableCell>
            <TableCell className="hidden @md:table-cell">{state}</TableCell>
            <TableCell className="pr-4"><ChevronRightIcon aria-hidden className="size-5 text-muted-foreground" /></TableCell>
          </TableRow>
        })}</TableBody>
      </Table></div>
    </Flow>
  </>
}

export function Data() {
  const { draft, actions } = useApp()
  const filled = Object.values(draft?.values ?? {}).filter(v => v.trim()).length
  return <>
    <PageHead title="Dados da criatura" lead={draft?.file ? `Lidos de ${draft.file}. Corrija só o que estiver errado.` : 'Copie os valores do inventário, sem equipamento que altere os stats.'}>{!draft?.file && <Button variant="outline" onClick={actions.preencher}>Preencher com um exemplo</Button>}</PageHead>
    <Flow aside={<Summary><ul className="divide-y"><Fact label="Stats preenchidos">{filled} de 7</Fact></ul><Button size="lg" type="submit" form="f-dados" className="w-full">Ver resultado</Button></Summary>}>
      <DataForm className="grid gap-8" identity="grid content-start gap-5" stats="grid gap-4 grid-cols-[repeat(auto-fill,minmax(min(100%,12rem),1fr))]" />
    </Flow>
  </>
}

function Failure() {
  const { draft: d, actions } = useApp()
  const typed = d!.outcome === 'digitacao', wrong = d!.wrong ?? []
  return <>
    <PageHead title={typed ? 'Os valores não combinam entre si' : `${d!.name} não combina com este servidor`} lead={typed ? 'Por isso não dá para encontrar os níveis.' : 'O arquivo foi lido, mas os valores não batem com a configuração atual.'} />
    <Flow aside={<Summary><Alert>Níveis não encontrados</Alert>{typed
      ? <Button size="lg" className="w-full" onClick={() => { go('/adicionar/dados'); setTimeout(() => focusField(wrong[0].id), 90) }}>Corrigir {wrong[0].label}</Button>
      : <><Button size="lg" className="w-full" onClick={actions.tryOfficial}>Tentar com os oficiais</Button><LinkButton className="w-full" href="/configuracoes">Revisar configuração</LinkButton></>}</Summary>}>
      <div className="grid gap-4">
        <h2 className="text-lg font-semibold">Causa provável</h2>
        {typed ? <><p><strong>Algum dado foi digitado errado.</strong> Confira: {listText(wrong.map(w => w.label))}.</p><p>Veja também se a criatura estava sem equipamento e com o nível correto.</p><p className="text-muted-foreground">Neste protótipo, só os valores do exemplo são reconhecidos.</p></>
          : <><p><strong>Os multiplicadores do servidor estão diferentes.</strong></p><p>Se ela é de um servidor oficial, tente de novo com os multiplicadores oficiais. Sua configuração não será alterada.</p>
            <h2 className="mt-2 text-lg font-semibold">Outras causas possíveis</h2><ul className="list-disc space-y-1 pl-5"><li>A criatura vem de um mod que não está carregado.</li><li>O arquivo foi exportado antes de uma mudança no servidor.</li></ul></>}
      </div>
    </Flow>
  </>
}
export function Result() {
  const { draft, pending, settings } = useApp()
  const rows = useRows(), budget = useBudget(), { warn, next } = useContinue()
  if (draft!.outcome !== 'ok') return <Failure />
  const d = draft!, mut = settings.game === 'ASA' && d.origin === 'criada'
  const records = rows.filter(r => r.state === 'acima'), [top, n] = topStat(levelsOf(d))
  // Com a coluna de mutação, a tabela completa precisa de mais espaço
  const full = mut ? 'hidden @3xl:table-cell ' : 'hidden @2xl:table-cell ', note = mut ? '@3xl:hidden' : '@2xl:hidden'
  return <>
    <PageHead title={d.options ? 'Quantos pontos você colocou depois de domar?' : `Encontramos os níveis de ${d.name || d.species}`} lead={d.options ? 'Dois resultados dão os mesmos valores. Escolha o que você lembra.' : d.retried ? 'Resultado calculado com os multiplicadores oficiais.' : describe(d)} />
    <Stats items={pending ? [['Combinações possíveis', 2, 'Vida e Dano mudam'], ['Stats definidos', '4 de 6', 'Não dependem da escolha']] : [
      ['Ponto mais forte', n, statName(top)],
      ['Recordes', records.length, records.length ? listText(records.map(r => r.name)) : rows[0].state === 'primeira' ? `Primeiro ${d.species} da biblioteca` : 'Nenhum stat superou a biblioteca'],
      ['Níveis herdáveis', budget.wild, 'Passam para os filhotes'], ['Níveis domados', budget.tamed, 'Não são herdados']]} />
    <Flow flush asideFirst={!d.options} aside={<Summary>
      {pending ? <Alert tone="warn">Falta uma escolha antes de salvar.</Alert> : records.length > 0 && <p>Supera os {d.species} da sua biblioteca em <strong className="font-semibold">{listText(records.map(r => r.name))}</strong>.</p>}
      <div className="grid gap-2"><Button size="lg" className="w-full" onClick={next}>Continuar</Button><LinkButton className="w-full" href="/adicionar/dados">Corrigir dados</LinkButton></div>
      <Budget />
    </Summary>}>
      {d.options && <div className="grid gap-4 border-b p-4 md:p-6">{warn && <ChoiceWarning />}<OptionChoice /></div>}
      <div className="@container"><Table>
        <caption className="sr-only">Níveis por stat</caption>
        <TableHeader><TableRow className="hover:bg-transparent">
          <TableHead scope="col" className="pl-4">Stat</TableHead><TableHead scope="col" className={full + 'text-right'}>Valor</TableHead><TableHead scope="col" className="text-right">Selvagens</TableHead>
          {mut && <TableHead scope="col" className="hidden text-right @lg:table-cell">Mutação</TableHead>}<TableHead scope="col" className={full + 'text-right'}>Domados</TableHead>
          <TableHead scope="col" className={full + 'text-right'}>Seu melhor</TableHead><TableHead scope="col" className="hidden pr-4 pl-6 @lg:table-cell">Comparação</TableHead></TableRow></TableHeader>
        <TableBody>{rows.map(r => { const wait = r.state === 'pendente'; return <TableRow key={r.id}>
          <th scope="row" className="py-3 pl-4 text-left font-medium whitespace-normal">{r.name}
            <span className={'block font-normal text-muted-foreground ' + note}>{r.value}{r.tamed > 0 && `, ${r.tamed} domados`}{mut && r.mutation > 0 && <span className="@lg:hidden">, {r.mutation} de mutação</span>}</span><span className="mt-1 block font-normal @lg:hidden"><CompareTag row={r} /></span></th>
          <TableCell className={full + 'text-right text-muted-foreground tabular-nums'}>{r.value}</TableCell>
          <TableCell className="text-right text-lg font-semibold tabular-nums">{wait ? '?' : r.wild}</TableCell>
          {mut && <TableCell className="hidden text-right tabular-nums @lg:table-cell">{r.mutation}</TableCell>}
          <TableCell className={full + 'text-right tabular-nums'}>{wait ? '?' : r.tamed}</TableCell>
          <TableCell className={full + 'text-right text-muted-foreground tabular-nums'}>{r.best || '–'}</TableCell>
          <TableCell className="hidden pr-4 pl-6 @lg:table-cell"><CompareTag row={r} /></TableCell>
        </TableRow> })}</TableBody>
      </Table></div>
      <div className="border-t px-4 py-2"><LevelsHelp /></div>
    </Flow>
  </>
}
export const Save = () => <>
  <PageHead title="Salvar na biblioteca" lead="Só o nome é obrigatório." />
  <Flow aside={<Summary><div className="grid gap-2"><Button size="lg" type="submit" form="f-salvar" className="w-full">Salvar criatura</Button><LinkButton className="w-full" href="/adicionar/resultado">Voltar</LinkButton></div><Budget /></Summary>}>
    <SaveForm className="grid items-start gap-5 md:grid-cols-[repeat(auto-fit,minmax(min(100%,16rem),1fr))] [&_.more]:col-span-full" />
  </Flow>
</>
