import type { ComponentType, ReactNode } from 'react'
import { ArrowDownIcon, BanIcon, CheckIcon, CircleHelpIcon, EqualIcon, MarsIcon, PawPrintIcon, SnowflakeIcon, StarIcon, TrendingUpIcon, TriangleAlertIcon, VenusIcon } from 'lucide-react'
import { Badge } from '@/components/ui/badge'
import { Button } from '@/components/ui/button'
import { Card } from '@/components/ui/card'
import { cn } from '@/lib/utils'
import type { Row } from '@/core/store'

const TONES = {
  good: 'bg-teal-100 text-teal-900 dark:bg-teal-950 dark:text-teal-200',
  warn: 'bg-amber-100 text-amber-900 dark:bg-amber-950 dark:text-amber-200',
  bad: 'bg-destructive-soft text-destructive',
  plain: 'border-border',
  quiet: 'border-transparent px-0 text-muted-foreground',
}
export function Tag({ tone, icon: Icon, children }: { tone: keyof typeof TONES; icon: ComponentType<{ 'aria-hidden'?: boolean }>; children: ReactNode }) {
  return <Badge variant="outline" className={TONES[tone]}><Icon aria-hidden />{children}</Badge>
}
export function StatusTag({ status }: { status: string }) {
  if (status === 'Disponível') return <Tag tone="good" icon={CheckIcon}>Disponível</Tag>
  if (status === 'Em criopod') return <Tag tone="plain" icon={SnowflakeIcon}>Em criopod</Tag>
  return <Tag tone="quiet" icon={BanIcon}>{status}</Tag>
}
export function CompareTag({ row: r }: { row: Row }) {
  if (r.state === 'pendente') return <Tag tone="warn" icon={CircleHelpIcon}>Falta escolher</Tag>
  if (r.state === 'primeira') return <Tag tone="plain" icon={StarIcon}>Primeiro da espécie</Tag>
  if (r.state === 'acima') return <Tag tone="good" icon={TrendingUpIcon}>Recorde, {r.diff} acima</Tag>
  if (r.state === 'igual') return <Tag tone="plain" icon={EqualIcon}>Igual ao melhor</Tag>
  return <Tag tone="quiet" icon={ArrowDownIcon}>{-r.diff} abaixo</Tag>
}

/** Ícone neutro da criatura: mostra o sexo, que também aparece escrito. */
export function CreatureIcon({ sex, className }: { sex: string; className?: string }) {
  const Icon = sex === 'Fêmea' ? VenusIcon : sex === 'Macho' ? MarsIcon : PawPrintIcon
  return <span aria-hidden="true" className={cn('flex size-10 shrink-0 items-center justify-center rounded-lg bg-muted text-muted-foreground in-data-[state=selected]:bg-background [&_svg]:size-1/2', className)}><Icon /></span>
}
export const Alert = ({ tone = 'bad', children }: { tone?: 'bad' | 'warn'; children: ReactNode }) => (
  <p className={cn('flex items-start gap-2 rounded-lg px-3 py-2.5 font-medium', TONES[tone])}><TriangleAlertIcon aria-hidden className="mt-1 size-4 shrink-0" /><span>{children}</span></p>
)

export function PageHead({ title, lead, children }: { title: string; lead?: ReactNode; children?: ReactNode }) {
  return (
    <div className="flex flex-wrap items-end justify-between gap-4">
      <div className="min-w-0"><h1 tabIndex={-1} className="text-2xl font-semibold tracking-tight [overflow-wrap:anywhere]">{title}</h1>{lead && <p className="mt-1 text-muted-foreground [overflow-wrap:anywhere]">{lead}</p>}</div>
      {children && <div className="flex flex-wrap gap-2">{children}</div>}
    </div>
  )
}
export function Stats({ items }: { items: [label: string, value: ReactNode, detail: string][] }) {
  return (
    <dl className="grid grid-cols-[repeat(auto-fit,minmax(min(100%,10rem),1fr))] gap-3 md:gap-4">{items.map(([label, value, detail]) => (
      <Card key={label} size="sm" className="gap-1 px-4">
        <dt className="text-muted-foreground">{label}</dt>
        <dd><span className="block text-2xl font-semibold tabular-nums">{value}</span><span className="block text-[.9375rem] text-muted-foreground">{detail}</span></dd>
      </Card>
    ))}</dl>
  )
}
/** Linha rótulo e valor do painel de detalhes. */
export const Fact = ({ label, children }: { label: string; children: ReactNode }) => (
  <li className="flex min-h-11 items-center justify-between gap-4 py-2"><span className="shrink-0 text-muted-foreground">{label}</span><span className="text-right font-medium tabular-nums [overflow-wrap:anywhere]">{children}</span></li>
)
export const LinkButton = ({ href, children, variant = 'outline', className }: { href: string; children: ReactNode; variant?: 'outline' | 'default' | 'ghost'; className?: string }) =>
  <Button variant={variant} className={className} nativeButton={false} role="link" render={<a href={'#' + href} />}>{children}</Button>
