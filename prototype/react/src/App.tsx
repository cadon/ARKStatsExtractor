import type { ReactNode } from 'react'
import { ClockIcon, DnaIcon, HeartHandshakeIcon, LibraryIcon, MoonIcon, PlusIcon, SearchIcon, SettingsIcon, SunIcon } from 'lucide-react'
import { Button } from '@/components/ui/button'
import { Card, CardContent } from '@/components/ui/card'
import { Input } from '@/components/ui/input'
import { Sidebar, SidebarContent, SidebarGroup, SidebarHeader, SidebarInset, SidebarMenu, SidebarMenuBadge, SidebarMenuButton, SidebarMenuItem, SidebarProvider, SidebarTrigger, useSidebar } from '@/components/ui/sidebar'
import { Toaster } from '@/components/ui/sonner'
import { TooltipProvider } from '@/components/ui/tooltip'
import { Data, Origin, Result, Save } from '@/add'
import { Breeding } from '@/breeding'
import { LossDialog, SettingsForm } from '@/core/parts'
import { AppProvider, NAV, go, useApp } from '@/core/store'
import { Library } from '@/library'
import { LinkButton, PageHead } from '@/ui-bits'

const ICONS = [PlusIcon, LibraryIcon, HeartHandshakeIcon, ClockIcon, SettingsIcon]

function AppSidebar() {
  const { path, library } = useApp()
  const { setOpenMobile } = useSidebar()
  return (
    <Sidebar collapsible="icon">
      <nav aria-label="Principal" className="flex min-h-0 flex-1 flex-col"><SidebarHeader>
        <div className="flex h-10 items-center gap-2.5 px-1" translate="no">
          <span aria-hidden="true" className="flex size-9 shrink-0 items-center justify-center rounded-lg bg-primary text-primary-foreground"><DnaIcon className="size-5" /></span>
          <span className="truncate font-semibold group-data-[collapsible=icon]:hidden">ARK Smart Breeding</span>
        </div>
      </SidebarHeader>
      <SidebarContent><SidebarGroup><SidebarMenu>{NAV.map(([href, label], i) => {
        const Icon = ICONS[i], on = path.startsWith(href)
        return <SidebarMenuItem key={href}>
          <SidebarMenuButton isActive={on} tooltip={label} render={<a href={'#' + href} aria-current={on ? 'page' : undefined} onClick={() => setOpenMobile(false)} />}><Icon aria-hidden /><span>{label}</span></SidebarMenuButton>
          {i === 1 && <SidebarMenuBadge aria-hidden="true" className="right-2 text-[.9375rem]">{library.length}</SidebarMenuBadge>}
        </SidebarMenuItem>
      })}</SidebarMenu></SidebarGroup></SidebarContent></nav>
    </Sidebar>
  )
}

function Settings() {
  const { inProgress, draft } = useApp()
  return <><PageHead title="Configurações" lead="As mudanças valem na hora.">{inProgress && <LinkButton variant="default" href={draft?.outcome ? '/adicionar/resultado' : '/adicionar/dados'}>Voltar à criatura</LinkButton>}</PageHead>
    <Card className="max-w-3xl"><CardContent className="md:px-6 md:py-2"><SettingsForm className="grid gap-7" /></CardContent></Card></>
}
const later = (title: string, text: string) => () => <><PageHead title={title} lead={text} />
  <Card><CardContent className="grid justify-items-center gap-4 py-14 text-center"><h2 className="text-lg font-semibold">Esta área ainda não foi desenhada</h2><p className="text-muted-foreground">O protótipo cobre a adição de criaturas, a biblioteca e o breeding.</p><LinkButton href="/adicionar">Adicionar criatura</LinkButton></CardContent></Card></>

const SCREENS: Record<string, () => ReactNode> = {
  '/adicionar': Origin, '/adicionar/dados': Data, '/adicionar/resultado': Result, '/adicionar/salvar': Save, '/biblioteca': Library, '/configuracoes': Settings,
  '/breeding': Breeding,
  '/acompanhamento': later('Acompanhamento', 'Vai reunir filhotes em crescimento, timers e taming.'),
}

function Main() {
  const { path, settings, query, setQuery, live, actions } = useApp()
  const Screen = SCREENS[path]
  const game = settings.game === 'ASA' ? 'Ascended' : 'Evolved'
  return <>
    <a href="#conteudo" className="skip fixed top-3 left-3 z-50 rounded-lg bg-primary px-4 py-3 font-medium text-primary-foreground" onClick={e => { e.preventDefault(); document.querySelector<HTMLElement>('#conteudo')?.focus() }}>Ir para o conteúdo</a>
    <AppSidebar />
    <SidebarInset id="conteudo" tabIndex={-1} className="min-w-0">
      <header className="flex flex-wrap items-center gap-2 border-b px-4 py-2 md:px-6">
        <SidebarTrigger className="-ml-2" />
        <form role="search" className="relative min-w-0 flex-1 basis-40 sm:max-w-sm" onSubmit={e => { e.preventDefault(); go('/biblioteca') }}>
          <SearchIcon aria-hidden className="pointer-events-none absolute top-1/2 left-3 size-4 -translate-y-1/2 text-muted-foreground" />
          <Input id="busca" type="search" autoComplete="off" spellCheck={false} aria-label="Buscar na biblioteca por nome, espécie ou dono" placeholder="Buscar na biblioteca…" className="pl-9" value={query} onChange={e => setQuery(e.target.value)} />
        </form>
        <div className="ml-auto flex items-center gap-1">
          <LinkButton variant="ghost" href="/configuracoes" className="px-3 font-normal text-muted-foreground max-md:hidden"><span className="sr-only">Alterar jogo ou servidor: </span>{game}, {settings.server.toLowerCase()}</LinkButton>
          <Button variant="ghost" size="icon" aria-label="Alternar tema claro e escuro" onClick={() => actions.setSetting({ theme: document.documentElement.classList.contains('dark') ? 'light' : 'dark' })}><SunIcon aria-hidden className="size-5 dark:hidden" /><MoonIcon aria-hidden className="hidden size-5 dark:block" /></Button>
        </div>
      </header>
      <div className="mx-auto flex w-full max-w-[110rem] flex-col gap-6 p-4 md:p-6"><Screen key={path} /></div>
    </SidebarInset>
    <div role="status" className="sr-only">{live}</div>
    <LossDialog />
    <Toaster position="bottom-center" hotkey={['altKey', 'KeyT']} containerAriaLabel="Avisos" />
  </>
}
export default function App() { return <AppProvider><TooltipProvider><SidebarProvider><Main /></SidebarProvider></TooltipProvider></AppProvider> }
