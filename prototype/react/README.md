# Protótipo do Extrator: visual 5

Código-fonte de `../visual-5.html`. Todos os dados são fictícios e nada é enviado pela rede.

Feito com React, TypeScript, Vite, Tailwind CSS e shadcn/ui (variante Base UI, preset Nova). Os avisos com "Desfazer" usam o Sonner.

## Recompilar

Precisa de Node 22 ou mais novo. O repositório fica no OneDrive, então copie esta pasta para fora dele antes de instalar, para não sincronizar `node_modules`.

```
npm ci
npm run build
```

O resultado é um único arquivo, `dist/index.html`. Copie-o para `prototype/visual-5.html`. Para editar com recarga automática, use `npm run dev`.

## Onde fica cada coisa

- `src/App.tsx`: menu lateral, topo e rotas.
- `src/add.tsx`: Origem, Dados, Resultado e Salvar.
- `src/library.tsx`: tabela de stats, filtros, colunas e detalhes.
- `src/breeding.tsx`: pares sugeridos. As contas ficam em `src/core/breeding.ts` e seguem `BreedingScore.cs`.
- `src/core/`: dados fictícios, estado e formulários.
- `src/index.css`: cores dos temas claro e escuro.

## Licenças

- Fonte Geist, do pacote `@fontsource-variable/geist`: SIL Open Font License 1.1. Fica embutida no HTML.
- Ícones Lucide: ISC.
