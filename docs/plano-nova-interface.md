# Plano: nova interface para o ARK Smart Breeding

> Revisão 2: incorpora a análise crítica do plano, exceto os itens 9 (UX/UI) e 10 (estimativas), descartados por decisão do usuário.

> **Situação em 30/12/2026: fases 0 a 9 implementadas, com as lacunas listadas em [Situação final](#situação-final).** Nada foi enviado ao GitHub.

## Contexto
O app atual funciona, mas a interface é sobrecarregada, pouco acessível e difícil de usar: 16 abas principais, 125 itens de menu, cerca de 240 controles nas configurações, nenhum `AccessibleName` e textos de até 5,25 pt. O problema é de design; o cálculo em C# é bom e será mantido.

**Decisões tomadas:** app desktop Windows, em fork próprio, para ASA e ASE.

**Resultado esperado do MVP:** importar ou digitar uma criatura, entender o resultado, salvá-la na biblioteca e ver os melhores pares, em telas simples e usáveis só pelo teclado.

**Princípio:** a interface muda; os resultados e os dados, não. Extrações, mutações, pares sugeridos e arquivos de biblioteca devem ser equivalentes aos do app atual.

## Arquitetura

```text
ASB.Desktop ──┐
              ├──► ASB.UI ──► ASB.Application ──► ASB.Core
ASB.DevHost ──┘                     │
                                    └──► contratos ◄── ASB.Infrastructure
```

| Parte | Responsabilidade |
|---|---|
| `ASB.Core` (`net10.0`) | Modelos e algoritmos, sem WinForms |
| `ASB.Application` | Fluxos de extração, importação, biblioteca e breeding; define os contratos |
| `ASB.Infrastructure` | Arquivos, JSON, configurações, backups e monitoramento de pasta |
| `ASB.UI` (Razor Class Library) | Telas, componentes e estilos |
| `ASB.Desktop` (WPF + `BlazorWebView`) | App instalado e integração com o Windows |
| `ASB.DevHost` (Blazor Server, só dev) | Mesmas telas no navegador, para testes visuais e de acessibilidade |
| `ARKBreedingStats.Tests/Reference` | Testes de referência (já existem); passam a rodar também contra o Core |

- **Começar enxuto:** `Application` e `Infrastructure` nascem como pastas e namespaces próprios, e só viram projetos separados se necessário.
- **WPF em vez de MAUI:** o repositório já usa WPF, não exige workload extra e facilita trazer o overlay depois. Confirmado na fase 2; o projeto precisa mirar `net10.0-windows10.0.17763.0` ou superior, exigência do WebView2.
- **Arquivos vinculados são transição, não destino:** o Core compila arquivos de `ARKBreedingStats/` por `<Compile Include Link>`, com uma lista explícita, sem curingas. Toda mudança neles exige compilar e testar os dois apps.
- **O app antigo continua compilando e funcionando** durante todo o processo.

### Serviços

| Serviço | Responsabilidade | Origem |
|---|---|---|
| `ExtractionService` | Extrair níveis, com as novas tentativas de bebê selvagem reivindicado e Troodonism | `ExtractLevels`, `ExtractionFailed` |
| `ExtractionValidationService` | Validar somas, recalcular após escolha manual, definir níveis desconhecidos | `ShowSumOfChosenLevels`, `SetLevelCombination`, `SetWildUnknownLevelsAccordingToOthers` |
| `MutationResolutionService` | Separar níveis selvagens e de mutação usando pais e biblioteca | `UpdateMutationLevels` |
| `CreatureImportService` | Importar, reconhecer criatura existente, preservar seus dados e resolver pais | `ExtractValuesInExtractor`, `IsCreatureAlreadyInLibrary`, `SetParentsOfCreatureCreatePlaceholderIfNeeded` |
| `BreedingRecommendationService` | Selecionar candidatos, aplicar restrições, pontuar, ordenar e explicar | `BreedingPlan.cs`, `BreedingScore.cs` |

Os métodos dos quatro primeiros estão em `ARKBreedingStats/Form1.extractor.cs`.

### Acoplamentos conhecidos

| Arquivo (em `ARKBreedingStats/`) | Problema | Tratamento |
|---|---|---|
| `BreedingPlanning/BreedingScore.cs` | Usa enums de `uiControls/StatWeighting.cs` (WinForms) | Mover os enums para um arquivo sem interface |
| `library/CreatureCollection.cs` | Global `CurrentCreatureCollection`; usa `Form1.ColorOptionsWantedRegions` | Contexto explícito; opções por parâmetro |
| `values/Values.cs` | Instância global `Values.V`, `MessageBox` e configurações | Encapsular; na transição, uma única biblioteca ativa por vez |
| `values/TamingFoodData.cs`, `values/ServerMultipliersPresets.cs` | Pedem decisão ao usuário por caixa de diálogo | Devolver erro; a interface decide |
| `importExportGun/ImportExportGun.cs` | Lê `wildLevelStep` da biblioteca global | Receber por parâmetro |
| `library/Creature.cs` | Depende de `Utils.cs`, que mistura cálculo e interface | Separar as funções puras |
| `species/Species.cs`, `BreedingScore.cs` | `Properties.Settings.Default` | `IAppSettings` |
| `FileService.cs` | Caminhos ligados ao executável | Caminho de dados configurável |
| `values/ValuesFile.cs`, `species/CanHaveWildLevelExceptions.cs` | Mostram erros por `MessageBoxes` | Devolver erro; a interface decide |
| `mods/ModsManifest.cs` | Baixa arquivos pelo `Updater`, que usa WinForms | Separar o download das caixas de diálogo |
| `TimerListEntry.cs`, usado pela biblioteca | Guarda um `ListViewItem` | Tirar o item visual do modelo |
| `library/LevelColorStatusFlags.cs` | Usa os mesmos enums de `StatWeighting.cs` | Resolvido ao mover os enums |

Atenção: a classe `Stats` está em `Ark.cs`; `Stats.cs` contém `StatValueCalculation`. O Core precisa dos dois. Uma análise estática de 30/12/2026, a partir de extração, biblioteca e pares, estima de 50 a 60 arquivos no Core (sem contar importação e taming). É aproximada: a lista definitiva sai da compilação, na fase 2.

## Fases

| Fase | Entrega | Critério para avançar |
|---|---|---|
| 0 | Ambiente e diagnóstico | App original compila e testes passam |
| 1 | Protótipo e design | Fluxos aprovados pelo usuário |
| 2 | Prova de viabilidade técnica | Extração real sem WinForms |
| 3 | Testes de referência | Resultados reproduzíveis para ASA e ASE |
| 4 | Core e configurações | Cálculos equivalentes confirmados |
| 5 | Biblioteca somente leitura | Dados e relacionamentos preservados |
| 6 | Extrator e importação | Extrações manuais e automáticas validadas |
| 7 | Persistência segura | Compatibilidade nos dois sentidos confirmada |
| 8 | Breeding | Recomendações equivalentes ao original |
| 9 | Validação e distribuição | Acessibilidade, desempenho e pacote aprovados |

As fases 1 e 2 são independentes e podem correr em paralelo. Código compartilhado só é alterado depois da fase 3.

### 0. Ambiente e diagnóstico
- Instalar o SDK do .NET 10.
- Baixar o submódulo `ArkSavegameToolkit`, exigido pelo projeto atual.
- Você cria o fork no GitHub. Depois: `upstream` = original, `origin` = seu fork, trabalho na branch `feature/new-ui`.
- Compilar e rodar os testes existentes para registrar o ponto de partida.
- O repositório está no OneDrive, que pode travar arquivos de `bin/obj`. Se ocorrer, mover o clone para fora dele. Até aqui, a compilação usa `--artifacts-path` apontando para fora do repositório.

**Situação: concluída em 30/12/2026.** SDK 10.0.405. Ponto de partida: a solução compila sem erros (44 avisos) e os 107 testes existentes passam.

### 1. Protótipo do Extrator
HTML/CSS navegável em `prototype/`, com dados fictícios:
1. **Origem:** importar arquivo ou digitar valores.
2. **Dados:** espécie, nível, selvagem/domada/criada e stats. Só aparecem os campos que se aplicam.
3. **Resultado:** níveis por stat e um resumo em linguagem simples. Se houver várias combinações, destacar onde é preciso escolher.
4. **Falha:** causa provável e ação sugerida, em vez de uma lista de possibilidades.
5. **Salvar:** nome, dono e pais, com os demais campos em "mais detalhes".

Inclui a navegação com 5 áreas: Adicionar, Biblioteca, Breeding, Acompanhamento e Configurações.

**Situação: concluída.** Fluxo aprovado pelo usuário em 29/12/2026 (`prototype/index.html`) e visual definitivo escolhido em 30/12/2026: `prototype/visual-5.html`, com código em `prototype/react/`. Ele também inclui a Biblioteca e o Breeding; Acompanhamento ainda não foi desenhado. O protótipo foi verificado com axe-core; falta o leitor de tela. As telas definitivas precisam repetir as duas verificações.

### 2. Prova de viabilidade técnica
Código descartável, sem alterar arquivos compartilhados, para responder:
1. Uma extração real roda sem inicializar o WinForms?
2. Uma biblioteca carrega sem inicializar o `Form1`?
3. Os pares são calculados sem instanciar controles visuais?
4. Uma tela Razor mínima abre no WPF com `BlazorWebView` e no DevHost?

Entrega: lista real de arquivos e dependências do Core. **Ponto de parada:** se alguma resposta for "não", a arquitetura é revista antes de seguir.

**Situação: concluída em 30/12/2026, com "sim" nas quatro.** O mesmo programa rodou contra o app antigo e contra um Core em `net10.0` puro, com dados fictícios:

| Pergunta | Resultado |
|---|---|
| Extração | 4.950 extrações (ASE e ASA; multiplicadores oficiais, personalizados e single-player), idênticas às do app antigo |
| Biblioteca | Arquivos gravados pelos dois são idênticos byte a byte, e cada um abre o do outro |
| Pares | 4.800 resultados de pares (2 jogos, 3 modos, 2 arquivos), com pontuação idêntica |
| Tela Razor | A mesma tela fez uma extração real no WPF e no navegador |

- O Core compilou com 46 arquivos vinculados, sem alterá-los, mais funções puras copiadas de `Utils.cs`.
- Janelas e downloads foram trocados por substitutos que lançam exceção, e nenhum foi acionado. Configurações, textos traduzidos e cores desejadas usaram valores fixos.
- **Não coberto:** importação de arquivos, bibliotecas com mods, uma biblioteca real e o que `Form1` faz ao abrir uma (`InitializeCollection`).
- **Esclarecido na fase 3:** em parte das criaturas domadas de teste, os níveis de origem não apareciam entre os resultados. A causa era a eficácia de 90% inventada, que gerava níveis impossíveis no jogo.

<details><summary>Arquivos vinculados</summary>

`Ark.cs`, `BreedingPlanning/BreedingScore.cs`, `BreedingPlanning/ColorGroup.cs`, `BreedingPlanning/ColorPattern.cs`, `BreedingPlanning/CurrentBreedingPair.cs`, `BreedingPlanning/Score.cs`, `Extraction.cs`, `FileService.cs`, `IncubationTimerEntry.cs`, `SpeciesOptions/SpeciesOptionBase.cs`, `SpeciesOptions/TopStatsSettings/ConsiderTopStats.cs`, `StatResult.cs`, `Stats.cs`, `TimerListEntry.cs`, `Traits/CreatureTrait.cs`, `Traits/TraitDefinition.cs`, `library/Creature.cs`, `library/CreatureCollection.cs`, `library/CreatureValues.cs`, `library/LevelColorStatusFlags.cs`, `library/Note.cs`, `library/Player.cs`, `library/TopLevels.cs`, `library/Tribe.cs`, `miscClasses/ValueMinMax.cs`, `mods/Mod.cs`, `mods/ModInfo.cs`, `mods/ModsManifest.cs`, `species/ARKColor.cs`, `species/ARKColors.cs`, `species/BreedingData.cs`, `species/BreedingPair.cs`, `species/CanHaveWildLevelExceptions.cs`, `species/ColorPattern.cs`, `species/ColorRegion.cs`, `species/CreatureColors.cs`, `species/Species.cs`, `species/SpeciesStat.cs`, `species/TamingData.cs`, `species/TamingFood.cs`, `species/Troodonism.cs`, `values/ServerMultipliers.cs`, `values/ServerMultipliersPresets.cs`, `values/TamingFoodData.cs`, `values/Values.cs`, `values/ValuesFile.cs`

</details>

### 3. Testes de referência (concluída)
Os testes estão em `ARKBreedingStats.Tests/Reference/` e comparam o código com os resultados gravados do app original. Os dados são fictícios.

- **Onde rodam:** no projeto de testes que já existia, então `build.ps1` e a CI os incluem sem alteração. A CI ainda não foi executada com eles.
- **Fluxo completo:** a janela original é usada oculta como referência do que está em `Form1.extractor.cs` (escolha da combinação, mutações pelos pais, reimportação). É essa referência que o `ExtractionService` e os outros serviços precisam reproduzir.
- **Para regravar de propósito:** definir `ASB_UPDATE_REFERENCE=1`, rodar os testes e revisar a diferença no git. Nunca é automático.
- **Resultado:** 121 testes passam (107 antigos e 14 novos). Oito defeitos inseridos de propósito numa cópia foram todos detectados.

| Cenário | Situação |
|---|---|
| Selvagem, domada e criada | Coberto: 15 espécies em detalhe e todas as domesticáveis numa verificação geral |
| ASA e ASE | Coberto |
| Multiplicadores personalizados e single-player | Coberto |
| Imprinting e mutagen | Coberto |
| Mutações herdadas no ASA | Coberto com um caso de pais e filhote; ampliar na fase 6 com casos ambíguos |
| Extração com múltiplas soluções | Coberto; a escolha manual entre combinações não |
| Reimportação de criatura existente | Coberto |
| Biblioteca com mods | Coberto com um mod fictício |
| Salvamento e reabertura | Coberto pelo formato do arquivo; a gravação com backup fica para a fase 7 |
| Pares selecionados e sua ordenação | Coberto no cálculo; os filtros de `BreedingPlan.cs` ficam para a fase 8 |
| Arquivos incompletos ou inválidos | Coberto |
| Troodonism e bebê selvagem reivindicado | Coberto |
| Bibliotecas grandes | Coberto com 5.000 criaturas |

**Não coberto:** exportações e bibliotecas reais, e arquivos `.sav` do export gun do ASE. `ExtractionTestCase.cs` não foi reaproveitado, porque o repositório não traz nenhum caso salvo.

**Defeitos encontrados no código original** (corrigidos na fase 4; as referências afetadas foram regravadas e revisadas):

| Defeito | Efeito | Local |
|---|---|---|
| Divisão por zero no cálculo do imprinting | O app trava ao extrair como criada uma espécie cuja comida não aumenta por nível. Só ocorre em variantes de chefe e missão, na rainha das abelhas e no Titanosaur | `Extraction.cs:580` e laço da linha 605 |
| Espécie sem comida | Erro ao extrair como criada (Tek Stryder e uma variante de missão) | `Extraction.cs:579` |
| Limite do stat não copiado no Troodonism | Todo valor calculado com Troodonism dá 0 desde setembro de 2025 | `Troodonism.cs`, `SelectStats` |
| Atlas sem multiplicadores completos | Erro ao aplicar os multiplicadores | `Values.cs`, `ApplyMultipliers` |
| Contador na direção errada | Possível travamento com multiplicador de mutação próprio e stat sem nível domado | `Extraction.cs:329` |

### 4. Core e configurações
- Criar o Core e tratar os acoplamentos listados, com mudanças pequenas.
- Criar o **contexto de configuração**, do qual a extração depende (`Values.ApplyMultipliers`): jogo, multiplicadores do servidor, single-player, estatísticas personalizadas por espécie, imprinting, velocidade e mods.
- Incluir as preferências que mudam resultados, como `SwitchFoodTaTm` e `MoveMutationLevelsOnExtractionIfUnique`.
- A tela completa de configurações pode vir depois.

**Situação: concluída.** `ASB.Core` compila os arquivos originais por vínculo, com substitutos pequenos em `ASB.Core/Compatibility` para o que dependia do Windows. Assim, só sete arquivos do projeto original mudaram (seis do app, para corrigir defeitos ou retirar dependências do Windows, e o projeto de testes).

### 5. Biblioteca somente leitura
- Abrir bibliotecas no formato atual (`1.13`), **sempre em cópias** durante o desenvolvimento.
- Tabela agrupada por espécie, com todos os stats em colunas, fundo conforme o nível e recordes marcados também com ícone.
- Ordenação por qualquer stat, usando a ordem anterior como desempate visível, além de potencial e número de recordes.
- Busca, filtros (situação, espécie, sexo e nível mínimo por stat), colunas opcionais e painel de detalhes. Em telas estreitas, a pessoa escolhe qual stat comparar.
- Abrir com aviso claro quando faltarem mods.

### 6. Extrator e importação
- Implementar os quatro serviços de extração e importação.
- Refazer em Razor, no `ASB.UI`, as telas do visual 5. O protótipo é em React e serve de referência de aparência e comportamento, não de código a copiar.
- Importar por seleção, arrastar e soltar ou pasta monitorada, reutilizando `ReadExportedCreature` e `ImportExportGun.LoadCreature`.
- Tratar a atualização automática de multiplicadores pelo Export Gun, avisando o usuário quando ela ocorrer.
- Até a fase 7, salvar apenas em memória ou em cópias.

### 7. Persistência segura
A biblioteca guarda também timers, incubação, pares, jogadores, tribos, notas, mods, multiplicadores e criaturas excluídas. Tudo deve ser preservado, mesmo sem tela no MVP. Critérios obrigatórios:
- Preservar campos desconhecidos do JSON.
- **Não acrescentar campos ao arquivo:** o app antigo os descartaria ao salvar. Dados exclusivos do app novo ficam em arquivo separado.
- Recusar gravação em versões de formato incompatíveis.
- Detectar alterações externas antes de sobrescrever, pois os dois apps podem usar o mesmo arquivo.
- Gravar em arquivo temporário, validar e só então substituir de forma atômica.
- Criar backup automático e testar sua recuperação.
- Preservar GUIDs, relacionamentos, datas e mutações.

### 8. Breeding
- Implementar o `BreedingRecommendationService` com as regras de `BreedingPlan.cs`: castradas, em crescimento, intervalo de reprodução, criopods, limite de mutações, filtros por servidor, dono, tribo e tags, pesos dos stats, limite de nível dos filhotes e espécies sem distinção de sexo.
- Mostrar o motivo de cada sugestão.
- Comparar com o original os pares **e a ordem**, não só a pontuação.

### 9. Validação e distribuição
- Completar a tela de configurações do MVP: servidor, jogo, mods, idioma, tema e tamanho do texto.
- Verificar acessibilidade e desempenho com bibliotecas grandes.
- Gerar um executável portátil para teste.

**Depois do MVP:** pedigree, timers, taming, infográficos, padrões de nome, savegame, OCR e overlay. Até lá, ficam no app antigo.

## Critérios de design
- WCAG 2.2 AA: contraste de 4,5:1, foco visível, uso completo por teclado e rótulos para leitor de tela.
- Texto base de 16 px, utilizável com zoom de 200%.
- Cor sempre acompanhada de texto ou ícone.
- Uma ação principal por tela; opções avançadas recolhidas.
- Tema claro e escuro; textos em PT-BR e inglês, reaproveitando `local/strings*.resx`.

## Verificação
- **Cálculo:** `dotnet test`, com resultados idênticos aos de referência, inclusive mutações.
- **App antigo:** compila e passa nos testes após cada mudança em arquivo compartilhado.
- **Biblioteca:** abrir, salvar e reabrir nos dois apps, em ambos os sentidos, comparando todos os dados.
- **Breeding:** mesmos pares, na mesma ordem, com os mesmos filtros.
- **Interface:** percorrer importar → extrair → salvar → ver par pelo `ASB.DevHost` e depois no `ASB.Desktop`, usando mouse e só teclado.
- **Acessibilidade:** axe-core sem violações graves, mais uma passada com o Narrador do Windows.
- **Casos reais:** você confere algumas criaturas suas contra o app atual.

## Tempo estimado (trabalho do Claude, sem contar suas revisões)

| Fase | Estimativa |
|---|---|
| 0. Ambiente | 10 a 20 min |
| 1. Protótipo | 10 a 20 min |
| 2. Prova de viabilidade | 20 a 40 min |
| 3. Testes de referência | 30 a 60 min |
| 4. Core e configurações | 45 a 90 min |
| 5. Biblioteca (leitura) | 30 a 60 min |
| 6. Extrator e importação | 1 a 2 h |
| 7. Persistência segura | 30 a 60 min |
| 8. Breeding | 45 a 90 min |
| 9. Validação e pacote | 30 a 60 min |
| **Total** | **cerca de 5 a 10 h** |

O total subiu em relação à primeira versão (3 a 6 h) porque o escopo aumentou. As fases 3 em diante serão reavaliadas após a fase 2.

## Riscos

| Risco | Gravidade | Mitigação |
|---|---|---|
| Core mais acoplado do que parece | Crítica | Prova de viabilidade antes da arquitetura definitiva |
| Mutações distribuídas errado, com resultado aparentemente correto | Crítica | Serviço próprio e casos com pais e criatura existente |
| Perda de dados na biblioteca | Crítica | Critérios da fase 7 e uso de cópias |
| Par inválido com pontuação correta | Alta | Comparar filtros, pares e ordem com o original |
| Conflitos com atualizações do original | Média | Lista explícita de arquivos, mudanças pequenas e testes nos dois apps |

## Situação final

### Verificado
| O quê | Resultado |
|---|---|
| Testes do app original | 122 de 122 |
| Testes do app novo | 145 de 145, incluindo os mesmos arquivos de referência do original |
| Extração e importação | Iguais às da janela original em todos os casos de referência |
| Pares sugeridos | Mesmos pares, na mesma ordem, em 213 combinações de espécie, objetivo e filtro |
| Criaturas reais | 13 exportações do ASA importadas; níveis e cores conferidos com o app original aberto |
| Gravação | Backup, gravação atômica, conflito com outro programa, campos e espécies desconhecidos preservados |
| Acessibilidade | axe-core sem violações em todas as páginas, nos temas claro e escuro, em 1440, 700 e 380 px, e com o maior texto |
| Teclado | Pular para o conteúdo, foco visível, erros focados, diálogos e menus |
| Biblioteca com 2.520 criaturas | Abre em 0,5 s, busca em 0,25 s, primeira abertura do Breeding em 2,4 s |
| Leitura da tela e sobreposição | Captura, leitura e janela sobreposta testadas com uma janela que imita o inventário do jogo |
| Atualização do app | Troca de versão testada entre duas pastas locais; download testado só com respostas simuladas |
| Savegame por FTP | Baixado de um servidor local de teste: arquivo mais novo, senha errada, arquivo ausente e certificado desconhecido |
| Fidelidade ao protótipo | Adicionar, Dados, Resultado, Falha, Salvar, Biblioteca, Breeding e Configurações medidos lado a lado; mesmas proporções, em 87,5% do tamanho |
| Pacote | Executável publicado, aberto e testado nesta máquina |

### Comparação com o app original
| Função do original | No app novo |
|---|---|
| Extractor | Adicionar: arquivo, pasta monitorada, arrastar e soltar, digitar, copiar e colar |
| Stat Testing, Level Solver | Biblioteca → Mais → Simular níveis |
| Library, filtros, seleção múltipla, repetidas | Biblioteca |
| Library Info, cores | Espécies e cores |
| Pedigree | Ficha da criatura → Linhagem (uma visualização, em vez de três) |
| Breeding Plan | Breeding, inclusive pares por cores (objetivo “Reunir cores”) |
| Current Breeds, Raising, Timer, Taming, Notes, Player/Tribes | Acompanhamento |
| Infographic | Ficha resumida → Mais → Copiar como imagem |
| Padrões de nome | Configurações → Nomes |
| Multiplicadores, mods, valores do jogo | Configurações |
| Importar savegame do ASE, importar e exportar tabela | Importar em Adicionar → Outras formas; exportar em Biblioteca → Mais |
| Comandos de admin, traits, mutagen, cooldown | Ficha da criatura e seleção múltipla |
| Imagens das espécies | Nas listas e nas fichas, com as cores da criatura; ligadas por padrão, desligam em Configurações → Geral |
| OCR | Adicionar → Ler da tela do jogo |
| Sobreposição no jogo, dicas por voz | Configurações → Avançado → Sobreposição no jogo |
| Recebimento ao vivo do Export Gun | Configurações → Importação |
| Alteração manual dos stats de uma espécie | Configurações → Avançado → Valores das espécies |
| Multiplier Testing, Extraction Tests, criaturas fictícias | Configurações → Avançado |
| Atualização do aplicativo | Configurações → Geral |
| Edição dos níveis na tabela, no formato `40+5` (selvagens+mutação) | Biblioteca → Editar níveis |
| Configuração do servidor por endereço, multiplicadores do evento atual | Configurações → Servidor |
| Savegame por FTP, confirmação ao importar muitos arquivos | Configurações → Importação |
| Sons próprios e aviso antecipado dos timers, cor de destaque | Configurações → Geral |
| Paletas de cores dos níveis, padrões de uma biblioteca nova | Configurações → Biblioteca e backup |
| Modelo de OCR a partir de uma fonte | Adicionar → Ler da tela do jogo |

**Diferenças de propósito:**
- O FTP original aceita qualquer certificado. Aqui, um certificado desconhecido precisa ser confirmado por você, e a senha salva é criptografada pelo Windows.
- Mãe e Pai aparecem em Salvar só para criaturas criadas; no protótipo apareciam em todas.
- Configurações tem abas e mais opções do que o protótipo. As quatro dele (Jogo, Servidor, Tema e Tamanho do texto) ficam em Geral, com os mesmos textos.

**Diferença intencional:** ao escolher uma criatura de espécie sem sexo, o original não mostra pares; o app novo mostra.

### Não verificado
- Leitor de tela (Narrador ou NVDA).
- Leitura da tela, sobreposição e reconhecimento de voz com o jogo real.
- Servidores reais: Export Gun, multiplicadores do evento atual, FTP de um servidor alugado, download das imagens e atualização por uma versão publicada (o fork ainda não tem nenhuma).
- Importação de um savegame real do ASE e do Export Gun do ASE.
- O pacote em outro computador e a CI nova (`.github/workflows/modern-ui.yml`), que só roda depois de um push.
- Uma biblioteca gravada pelo app novo aberta na janela do original. O formato é gravado pelo mesmo código, e os testes comparam o arquivo.

### Como gerar
```powershell
.\build-modern-ui.ps1 -Publish -OutputPath C:\Temp\asb
```

O aplicativo original continua com `build.ps1`. A interface nova tem solução (`ASB.ModernUI.slnx`), script e CI próprios, para não gerar conflitos ao trazer atualizações do original.

## Próximo passo
Usar o app no dia a dia com uma cópia da biblioteca e testar com o jogo aberto o que está em “Não verificado”. Fazer commits ou push depende de autorização.
