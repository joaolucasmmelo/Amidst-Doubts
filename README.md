# Amidst Doubts

Unity 6000.3.24f1

## IMPORTANTE!!!

Lembrar de fechar a Unity quando for fazer pull de algum commit, pois ela não dá reload automático quando o commit entra e pode gerar confusões   :D

## Estrutura do projeto

Todo o conteúdo do jogo fica organizado dentro de `Assets/_Project/`. O prefixo `_` mantém essa pasta no topo da lista de pastas em alfabética dentro da Unity, dando um destaque para ela ou qualquer outra que queira fazer isso.

## Pastas dentro de `Assets/_Project`

- **Animations/** — Arquivos `.fbx` de animação (ex.: andar com pistola, andar para trás) usados pelos modelos dos personagens.
- **Audio/** — Sons do jogo, divididos em:
  - `Music/` — trilhas sonoras.
  - `SFX/` — efeitos sonoros.
- **Materials/** — Materiais (`.mat`) usados pelos modelos e cenas.
- **Models/** — Modelos 3D (`.fbx`) dos personagens e objetos.
- **Prefabs/** — Prefabs reutilizáveis do jogo.
- **Scenes/** — Cenas da Unity (`MainMenu`, `GameScene`, `_Sandbox` para testes).
- **Settings/** — Configurações de projeto, como perfis de render pipeline (URP para PC), volume profile e *principalmente* mapas de input (Input System) para gerenciar os controles do jogador em determinado contexto.
- **Textures/** — Texturas usadas nos materiais, incluindo um conjunto de texturas placeholder/greybox para prototipagem de fases. É muito importante lembrar que por uma textura diretamente num objeto, é criada uma pasta materials e dentro a unity já cria um material daquela textura automaticamente, então seria precisa mover esses materials para a pasta `Assets/_Project/Materials`
- **_Scripts/** — Código-fonte em C#, organizado por área:
  - `Units/` — scripts organizados por unidade/personagem, um subpasta para cada uma (ex.: `Jack` para o jogador, `Crawler`, `Hollow` e `Victor` para inimigos). Cada script de comportamento específico daquela unidade fica dentro da sua respectiva subpasta.
  - `ScriptableObjects/` — definições de dados via ScriptableObject.
  - `UI/` — scripts de interface do usuário.
  - `Utilities/` — funções e classes utilitárias genéricas.
  - `PlayerController.cs` — controle principal do jogador.

## Como abrir o projeto

1. Instale o Unity Hub e a versão `6000.3.24f1` do Unity.
2. Abra o projeto pela raiz do repositório (a pasta que contém `Assets/`, `Packages/` e `ProjectSettings/`).
