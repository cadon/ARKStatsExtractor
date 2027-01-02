import { createContext, useContext, useEffect, useRef, useState, type FormEvent, type ReactNode } from 'react'
import { TriangleAlertIcon } from 'lucide-react'
import { AlertDialog, AlertDialogAction, AlertDialogCancel, AlertDialogContent, AlertDialogDescription, AlertDialogFooter, AlertDialogHeader, AlertDialogTitle } from '@/components/ui/alert-dialog'
import { Input } from '@/components/ui/input'
import { RadioGroup, RadioGroupItem } from '@/components/ui/radio-group'
import { Select, SelectContent, SelectItem, SelectTrigger, SelectValue } from '@/components/ui/select'
import { Textarea } from '@/components/ui/textarea'
import { cn } from '@/lib/utils'
import { ORIGINS, SPECIES, STATS, STATUSES, type Origin } from './data'
import { go, parentOptions, useApp, type Draft, type FieldError, type Settings } from './store'

// ---------- Erros ----------
const Errors = createContext<FieldError[]>([])
export const focusField = (id: string) => (document.getElementById(id) ?? document.querySelector<HTMLElement>(`#${id}-g [role="radio"][tabindex="0"], #${id}-g [role="radio"]`))?.focus()

/** Formulário com resumo de erros no topo, ligado a cada campo. */
export function ErrorForm({ id, submit, className, children }: { id: string; submit: () => FieldError[]; className?: string; children: ReactNode }) {
  const [state, setState] = useState<{ errors: FieldError[]; n: number }>({ errors: [], n: 0 })
  const box = useRef<HTMLDivElement>(null)
  useEffect(() => { if (state.errors.length) box.current?.focus() }, [state])
  const onSubmit = (e: FormEvent) => { e.preventDefault(); const errors = submit(); setState(s => ({ errors, n: s.n + 1 })) }
  return (
    <Errors value={state.errors}>
      {state.errors.length > 0 && (
        <div ref={box} tabIndex={-1} role="group" aria-labelledby={id + '-err'} className="notice mb-6">
          <h2 id={id + '-err'} className="text-lg font-bold">Corrija para continuar</h2>
          <ul className="mt-1">{state.errors.map(e => (
            <li key={e.id}><a className="inline-flex min-h-8 items-center underline underline-offset-4" href={'#' + e.id} onClick={ev => { ev.preventDefault(); focusField(e.id) }}>{e.msg}</a></li>
          ))}</ul>
        </div>
      )}
      <form id={id} noValidate onSubmit={onSubmit} className={className}>{children}</form>
    </Errors>
  )
}
export function Notice({ children, tone = 'error' }: { children: ReactNode; tone?: 'error' | 'ok' }) {
  return <div className={cn('notice flex gap-3', tone === 'ok' && 'notice-ok')}>{tone === 'error' && <TriangleAlertIcon aria-hidden className="mt-0.5 size-5 shrink-0" />}<div className="grid gap-1">{children}</div></div>
}

// ---------- Campos ----------
function useField(id: string, hint?: string) {
  const error = useContext(Errors).find(e => e.id === id)?.msg
  return { error, aria: { 'aria-invalid': error ? true : undefined, 'aria-describedby': [hint && id + '-h', error && id + '-e'].filter(Boolean).join(' ') || undefined } }
}
function Wrap({ id, label, hint, error, children, className }: { id: string; label: string; hint?: string; error?: string; children: ReactNode; className?: string }) {
  return (
    <div className={cn('field', className)}>
      <label htmlFor={id} id={id + '-l'} className="field-label">{label}</label>
      {children}
      {error && <p id={id + '-e'} className="field-error"><TriangleAlertIcon aria-hidden className="size-4 shrink-0" />{error}</p>}
      {hint && <p id={id + '-h'} className="field-hint">{hint}</p>}
    </div>
  )
}
export function Field({ id, label, hint, value, onChange, list, numeric, className }: { id: string; label: string; hint?: string; value: string; onChange: (v: string) => void; list?: string; numeric?: boolean; className?: string }) {
  const { error, aria } = useField(id, hint)
  return <Wrap {...{ id, label, hint, error, className }}><Input id={id} name={id} value={value} list={list} inputMode={numeric ? 'decimal' : undefined} autoComplete="off" onChange={e => onChange(e.target.value)} {...aria} /></Wrap>
}
export function SelectField({ id, label, hint, value, options, onChange, className }: { id: string; label: string; hint?: string; value: string; options: string[]; onChange: (v: string) => void; className?: string }) {
  const { error, aria } = useField(id, hint)
  return (
    <Wrap {...{ id, label, hint, error, className }}>
      <Select value={value || options[0]} onValueChange={v => onChange(v as string)}>
        <SelectTrigger id={id} aria-labelledby={`${id}-l ${id}`} {...aria}><SelectValue /></SelectTrigger>
        <SelectContent>{options.map(o => <SelectItem key={o} value={o}>{o}</SelectItem>)}</SelectContent>
      </Select>
    </Wrap>
  )
}
/** Opções lado a lado: o rótulo inteiro é clicável. */
export function Choice<T extends string>({ id, label, hint, value, options, onChange, className }: { id: string; label: string; hint?: string; value: T | ''; options: readonly (readonly [T, string, string?])[]; onChange: (v: T) => void; className?: string }) {
  return (
    <div className={cn('field', className)} id={id + '-g'}>
      <span id={id + '-l'} className="field-label">{label}</span>
      <RadioGroup value={value} onValueChange={v => onChange(v as T)} aria-labelledby={id + '-l'} aria-describedby={hint ? id + '-h' : undefined} className="flex flex-wrap gap-2">
        {options.map(([v, text, detail]) => (
          <label key={v} className="option"><RadioGroupItem value={v} /><span>{text}{detail && <small>{detail}</small>}</span></label>
        ))}
      </RadioGroup>
      {hint && <p id={id + '-h'} className="field-hint">{hint}</p>}
    </div>
  )
}

// ---------- Formulários do fluxo ----------
const blank: Draft = { species: '', level: '', origin: 'domada', te: '', imprint: '', values: Object.fromEntries(STATS.map(s => [s[0], ''])) as Draft['values'], name: '', sex: '', owner: '', tribe: '', mother: '', father: '', status: '', notes: '' }

export function DataForm({ className, identity, stats }: { className?: string; identity?: string; stats?: string }) {
  const { draft, actions } = useApp()
  const d = draft ?? blank, edit = actions.editData
  return (
    <ErrorForm id="f-dados" submit={actions.submitData} className={className}>
      <section className={identity} aria-labelledby="h-id">
        <h2 id="h-id" className="sr-only">A criatura</h2>
        <Field id="species" label="Espécie" hint="Digite as primeiras letras e escolha na lista." list="especies" value={d.species} onChange={species => edit({ species })} />
        <datalist id="especies">{SPECIES.map(s => <option key={s} value={s} />)}</datalist>
        <Field id="level" label="Nível total" hint="O nível atual, já com os pontos que você distribuiu." numeric value={d.level} onChange={level => edit({ level })} />
        <Choice<Origin> id="origin" label="Como você conseguiu a criatura?" hint="Use “Criada por você” para filhotes." options={ORIGINS} value={d.origin} onChange={origin => edit({ origin })} />
        {d.origin === 'domada' && <Field id="te" label="Eficácia da domesticação (%)" hint="Deixe vazio se não souber." numeric value={d.te} onChange={te => edit({ te })} />}
        {d.origin === 'criada' && <Field id="imprint" label="Imprinting (%)" hint="De 0 a 100, como aparece no jogo." numeric value={d.imprint} onChange={imprint => edit({ imprint })} />}
      </section>
      <section aria-labelledby="h-st">
        <h2 id="h-st" className="section-title">Valores dos stats</h2>
        <p className="field-hint mb-3">Use o valor máximo. Em “9.000 / 9.460”, digite 9.460.</p>
        <div className={stats}>{STATS.map(([id, label]) => <Field key={id} id={'s-' + id} label={label} numeric value={d.values[id]} onChange={v => edit({ values: { ...d.values, [id]: v } })} />)}</div>
      </section>
    </ErrorForm>
  )
}

export function SaveForm({ className }: { className?: string }) {
  const { draft: d, library, actions } = useApp()
  // Sugere um nome uma única vez, para o campo poder ficar vazio
  const suggested = useRef(false)
  useEffect(() => { if (d && !d.name && !suggested.current) actions.editSave({ name: `${d.species} ${d.level}` }); suggested.current = true }, [d, actions])
  if (!d) return null
  const edit = actions.editSave
  return (
    <ErrorForm id="f-salvar" submit={actions.save} className={className}>
      <Field id="name" label="Nome" hint="Obrigatório. Como a criatura aparece na sua biblioteca." value={d.name} onChange={name => edit({ name })} />
      <SelectField id="sex" label="Sexo" hint="Necessário para sugerir pares." options={['Não sei', 'Fêmea', 'Macho']} value={d.sex} onChange={sex => edit({ sex })} />
      <Field id="owner" label="Dono" hint="Opcional. Útil quando a tribo divide a biblioteca." value={d.owner} onChange={owner => edit({ owner })} />
      <SelectField id="mother" label="Mãe" hint="Opcional. Ajuda a reconhecer mutações." options={parentOptions(library, 'Fêmea', d.species)} value={d.mother} onChange={mother => edit({ mother })} />
      <SelectField id="father" label="Pai" hint="Opcional. Ajuda a reconhecer mutações." options={parentOptions(library, 'Macho', d.species)} value={d.father} onChange={father => edit({ father })} />
      <details className="more">
        <summary className="flex min-h-11 items-center font-semibold underline underline-offset-4">Mais detalhes</summary>
        <div className={className}>
          <Field id="tribe" label="Tribo" hint="Opcional." value={d.tribe} onChange={tribe => edit({ tribe })} />
          <SelectField id="status" label="Situação" hint="Só criaturas disponíveis entram nas sugestões de pares." options={STATUSES} value={d.status} onChange={status => edit({ status })} />
          <Notes value={d.notes} onChange={notes => edit({ notes })} />
        </div>
      </details>
    </ErrorForm>
  )
}
const Notes = ({ value, onChange }: { value: string; onChange: (v: string) => void }) => (
  <Wrap id="notes" label="Anotações" hint="Texto livre, só para você."><Textarea id="notes" rows={3} value={value} onChange={e => onChange(e.target.value)} aria-describedby="notes-h" /></Wrap>
)

export function SettingsForm({ className }: { className?: string }) {
  const { settings: s, actions } = useApp()
  const set = actions.setSetting
  return (
    <form className={className} onSubmit={e => e.preventDefault()}>
      <Choice id="game" label="Jogo" hint="O cálculo e as mutações mudam entre os dois jogos." options={[['ASA', 'Ascended'], ['ASE', 'Evolved']] as const} value={s.game} onChange={game => set({ game })} />
      <Choice id="server" label="Servidor" hint="Servidores personalizados podem ter multiplicadores diferentes." options={[['Servidor oficial', 'Oficial'], ['Servidor personalizado', 'Personalizado']] as const} value={s.server} onChange={server => set({ server })} />
      <Choice<Settings['theme']> id="theme" label="Tema" options={[['dark', 'Escuro'], ['light', 'Claro'], ['auto', 'Do Windows']]} value={s.theme} onChange={theme => set({ theme })} />
      <Choice<Settings['size']> id="size" label="Tamanho do texto" hint="Aumenta textos e controles juntos." options={[['normal', 'Normal'], ['grande', 'Grande'], ['maior', 'Maior']]} value={s.size} onChange={size => set({ size })} />
    </form>
  )
}

/** Trovão: duas combinações dão os mesmos valores. */
export function OptionChoice() {
  const { draft, actions } = useApp()
  if (!draft?.options) return null
  return <Choice id="option" className="option-choice" label="Pontos colocados depois de domar" value={draft.option === undefined ? '' : String(draft.option)} onChange={v => actions.choose(Number(v))}
    options={draft.options.map((o, i) => [String(i), `${o.vida![1]} em Vida, ${o.dano![1]} em Dano`, `Selvagens: Vida ${o.vida![0]}, Dano ${o.dano![0]}`] as const)} />
}
/** Continuar só avança depois da escolha; sem ela, explica e leva o foco às opções. */
export function useContinue() {
  const { pending } = useApp()
  const [warn, setWarn] = useState(false)
  return {
    warn: warn && pending,
    next: () => { if (!pending) return go('/adicionar/salvar'); setWarn(true); setTimeout(() => { const g = document.getElementById('option-g'); g?.scrollIntoView({ block: 'center' }); g?.querySelector<HTMLElement>('[role="radio"]')?.focus() }, 30) },
  }
}
export const ChoiceWarning = () => <div role="alert"><Notice><p><strong>Escolha uma das duas opções para continuar.</strong></p></Notice></div>

export function LevelsHelp() {
  return (
    <details className="more"><summary className="flex min-h-11 items-center font-semibold underline underline-offset-4">O que significam esses níveis?</summary>
      <div className="grid gap-2 py-2">
        <p><strong>Selvagens</strong> passam para os filhotes: são os que importam para breeding.</p>
        <p><strong>Mutação</strong> também passa para os filhotes e aparece só no ASA, em criaturas criadas.</p>
        <p><strong>Domados</strong> são os pontos que você distribuiu. Eles não são herdados.</p>
      </div></details>
  )
}

// ---------- Peças do app ----------
export function LossDialog() {
  const { pendingLoss, draft, actions } = useApp()
  const what = draft?.name || draft?.species || 'esta criatura'
  return (
    <AlertDialog open={!!pendingLoss} onOpenChange={open => { if (!open) actions.cancelLoss() }}>
      <AlertDialogContent>
        <AlertDialogHeader>
          <AlertDialogTitle>Descartar {what}?</AlertDialogTitle>
          <AlertDialogDescription>Os dados ainda não foram salvos na biblioteca e serão perdidos. Isso não pode ser desfeito.</AlertDialogDescription>
        </AlertDialogHeader>
        <AlertDialogFooter>
          <AlertDialogCancel>Manter {what}</AlertDialogCancel>
          <AlertDialogAction variant="destructive" onClick={actions.confirmLoss}>Descartar</AlertDialogAction>
        </AlertDialogFooter>
      </AlertDialogContent>
    </AlertDialog>
  )
}
