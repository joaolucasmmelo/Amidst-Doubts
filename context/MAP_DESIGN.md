# Design do Mapa: Casa Antiga

Design do primeiro mapa jogável: uma casa antiga abandonada, 2 andares, cerca de 30 minutos. Inspirado na estrutura dos mapas de RE2/RE3 (hub, trancas e chaves, atalhos, backtracking com tensão, safe rooms espaçadas). Peças e regras do kit em [MAP_ASSETS.md](MAP_ASSETS.md); salas, zonas e passagens em [ENEMY_SYSTEM.md](ENEMY_SYSTEM.md).

---

## 1. Premissa

O jogador entra na casa e a porta da frente emperra atrás dele. Objetivo: **sair pela porta dos fundos da cozinha, trancada com cadeado**. Ele vê essa porta cedo e sabe para onde precisa voltar.

## 2. Cômodos

| # | Cômodo | Andar | Observação |
|---|---|---|---|
| 1 | Hall de entrada | Térreo | Hub, escada principal, porta da frente emperrada |
| 2 | Sala de estar | Térreo | Quadro com a dica da combinação |
| 3 | Sala de jantar | Térreo | |
| 4 | Cozinha | Térreo | Saída (cadeado) |
| 5 | Despensa | Térreo | Escura, Hollow, 🔑 Latão |
| 6 | Lavabo | Térreo | |
| 7 | Escritório | Térreo | Trancado (🔑 Latão); gaveta com combinação → 🔑 Ferro; porta para o hall com ferrolho por dentro (atalho) |
| 8 | Corredor de serviço | Térreo | Liga cozinha e hall |
| 9 | Quarto da empregada | Térreo | Safe room 1 |
| 10 | Corredor de cima | Superior | Hub 2, mezanino em volta da escada |
| 11 | Quarto da criança | Superior | Trancado (🔑 Ferro); metade do código do cofre |
| 12 | Banheiro compartilhado | Superior | Liga quarto da criança e quarto do casal |
| 13 | Quarto do casal | Superior | Trancado por dentro, entrada pelo banheiro; cofre com 🔑 Cadeado |
| 14 | Sala de costura | Superior | Trancada (🔑 Ferro); outra metade do código |
| 15 | Quarto de hóspedes | Superior | Safe room 2 |
| 16 | Topo da escada de serviço | Superior | Porta destranca só deste lado (atalho) |
| 17 | Escada de serviço | Entre andares | Desce ao corredor de serviço |

## 3. Ligações

```
ANDAR DE CIMA
  [Costura]--[Corredor de cima]--[Hóspedes 🟢]
                  |         |
          [Q. Criança]   [Topo esc. serviço]
                  |               |  (só abre daqui de cima)
            [Banheiro]            |
                  |               |
            [Q. Casal]            |
                  |               |
            (escada principal)    |
                  |               |
TÉRREO            |               |
  [Estar]------[HALL]------[Escritório]
     |            |  \
  [Jantar]   [Lavabo] [Corredor serviço]--[Empregada 🟢]
     |                      |
  [Cozinha]-----------------+
     |    \
 [Despensa] [SAÍDA 🔒 cadeado]
```

## 4. Caminho crítico

1. **Ato 1 (~8 min):** hall → estar (primeiro Hollow, ouvido antes de visto) → jantar → cozinha (vê a saída) → despensa (🔑 Latão). Safe room 1 no caminho.
2. **Ato 2 (~8 min):** 🔑 Latão abre o escritório. Combinação da gaveta no quadro da sala de estar → 🔑 Ferro. Ferrolho do escritório vira atalho para o hall.
3. **Ato 3 (~10 min):** 🔑 Ferro abre quarto da criança e sala de costura (cada um com metade do código). Banheiro → quarto do casal → cofre → 🔑 Cadeado. Safe room 2 no corredor de cima.
4. **Ato 4 (~4 min):** pegar a 🔑 Cadeado solta mais Hollows (inclusive em cômodos já limpos). Atalho: destrancar a escada de serviço por cima, descer à cozinha, sair. Final no quintal a decidir.

## 4b. Planta (grade de 2 m, norte para cima, X leste, Z norte)

Pé-direito 3 m, laje 0,2 m, andar de cima a +3,2 m. Paredes de 0,2 m nas linhas da grade; o piso de cada cômodo vai até o meio da parede. Toda porta/vão ocupa um trecho de 2 m de parede (porta do prefab `Walls/WallDoor` com vão de 1,2 m; vão aberto com verga a 2,5 m).

```
ANDAR DE CIMA (+3,2 m)
 16 +---------------+
 13 |    Q.CASAL    |
 12 |               +-----------+-----------+---+
 11 |               B           K           | E |
 10 +DDD------------|           |           | S |
  9 |               |        ###|           |#C#|
  8 |   BANHEIRO    |        ###|  COSTURA  |#.#|
  6 +DDD------------| CORREDOR##|           |#E#|
  5 |               |        ###|           |#R#|
  4 |               |           +-----------| V |
  3 |   Q.CRIANCA   K           |           B   |
  2 |               |           | HOSPEDES* +---+
  1 |               |           D           |
  0 +---------------+-----------+-----------+
    0   2   4   6   8   10  12  14  16  18  20  22

TÉRREO
 18                 +----CCC----+---+-------+
 17                 |           D D |       |
 15 |               D  COZINHA  | S |EMPREG*|
 12 |    JANTAR     +--------DDD+---+----DDD+---+
 11 |               |     CORREDOR SERV     O E |
 10 |               +DDD---------DDD--------| S |
  9 |               |        ^^^|           |vCv|
  8 +--------OOO----+        ^^^|  LAVABO   |v.v|
  6 |               |        ^^^+-----------|vEv|
  5 |               |   HALL ^^^|           |vRv|
  4 |     ESTAR     |           |           | V |
  3 |               D           |ESCRITORIO |   |
  1 |               |           L           |
  0 +---------------+----FFF----+-----------+
```

`D` porta, `O` vão aberto, `F` porta da frente emperrada (falsa), `C` saída com cadeado (falsa por enquanto), `L` 🔑 Latão, `K` 🔑 Ferro, `B` ferrolho de um lado, `*` safe room, `^` escada principal (sobe para o norte, 6 m, 28°), `v` escada de serviço (sobe para o sul), `#` buraco da escada com corrimão.

Mudanças em relação ao fluxo: o escritório só tem a porta do hall (sem ferrolho); o atalho de ferrolho é a porta do quarto do casal para o corredor; a escada de serviço chega na safe room de hóspedes (ferrolho do lado dela); o lavabo abre para o corredor de serviço.

**Zonas:** Front (Hall, LivingRoom, DiningRoom, Study), Service (ServiceHall, Kitchen, Pantry, Restroom, MaidRoom, ServiceStairs), Upper (andar de cima). As coordenadas e portas ficam em `Editor/HouseBuilder.cs` (`Rooms`, `Openings`).

## 5. Inimigos e recursos (primeira ideia)

- 6 Hollows no início, mais 3 ou 4 depois da 🔑 Cadeado.
- Corredores estreitos (de cima e de serviço) para a tensão de fechar porta e desviar.
- Balas para matar uns 60% dos Hollows; o resto é desviar ou trancar do outro lado.

## 6. Sistemas que faltam para o mapa

- **Porta trancada com chave** (item do inventário do Raphael) e **porta com ferrolho de um lado só**.
- **Combinação** (gaveta) e **cofre** com código.
- **Gatilho de evento** (pegar a 🔑 Cadeado ativa novos Hollows).
- Escada entre andares (rampa no blockout).

---

## Status

### Onde paramos

Fluxo e planta aprovados. Parte 2 feita (não testada): **Tools > Amidst Doubts > Build House** (`Editor/HouseBuilder.cs`) cria `Scenes/House.unity` a partir do `_Sandbox` (só na primeira vez; remove `Level`, `Enemies`, `Floor` e `TestItem*`), monta o térreo (pisos e paredes como ProBuilder, portas do prefab `WallDoor`, vãos via `LevelObjectsMenu.BuildOpenPassage`, zonas e rooms, `SafeRoom` no MaidRoom), põe o player no hall, 2 Hollows de teste (jantar e cozinha), salva e roda o Bake Map. Rodar de novo substitui o `Level` inteiro (edições à mão nele se perdem). Portas trancadas ainda são portas comuns com a nota no nome (`[LOCK Brass]`).

Parte 2 testada (bake sem erros). Parte 3 feita (não testada): andar de cima (zona Upper, safe room GuestRoom), escadas como cunhas sólidas de ProBuilder (`StairPlan`; a principal tem `Passage` aberta no topo, com SideA descida até a rampa), patamar sólido da escada de serviço (`Landings`), buraco da escada no UpperHall com corrimão de 1 m, tetos só em cômodos sem nada em cima (cozinha, despensa, empregada, andar de cima, escada de serviço), paredes atravessando a laje (3,2 m) e faixa sobre portas/vãos até a laje, `Seed` explícita em toda room. A escada de serviço é uma room só de 2 andares (`levels = 2`).

Detalhes de implementação: corte de `Passage` afundado 0,5 m abaixo do chão (senão o chão fica na borda do volume e não é cortado) e 2,4 m de largura nos vãos.

Parte 4a feita (não testada): **trancas na `Door`**.
- Campos `key` (ItemData), `consumeKey`, `lockedMessage`, `bolt` (`None`/`SideA`/`SideB`; lado A = SideA da passagem, no gerador é o cômodo sul/oeste).
- Interagir trancada: ferrolho abre só do lado dele ("It's locked from the other side."); chave é usada sozinha se estiver no inventário (`Inventory.CountOf`/`Consume`), senão mostra `lockedMessage`. Destrancar só destranca; o próximo E abre.
- Trancada: não abre empurrando, `Allows` devolve false (inimigos não traçam rota por ela), `Hold` não abre, `Bash` só faz o som, sem dano. Gizmo amarelo "LOCK: <chave>" / "BOLT (SideA)".
- `UI/HUD/WorldMessage.cs`: `WorldMessage.Show(texto)`, linha de texto no rodapé da tela com fade (cria o próprio canvas).
- Sons `Sounds.DoorLocked` / `DoorUnlock` (mudos até ter os arquivos).
- Gerador: `OpeningPlan` com `key`/`consumeKey`/`lockedMessage`/`bolt`; cria as chaves `ScriptableObjects/Keys/` (BrassKey, IronKey, PadlockKey, não descartáveis) e atualiza o ItemDatabase; põe `Pickup_BrassKey` na despensa e `Pickup_IronKey` no escritório (prefab `TestItem`, provisório até gaveta e cofre).
- **Porta com chave usa o `PuzzleObject` do Raphael** (campo `keyLock` da `Door`): o gerador cria um filho `Lock` no `Hinge` (plaquinha perto da borda livre, sem collider) com `PuzzleObject` pedindo a chave (`consume` = `consumeKey`) e `onSolved`/`onRestoredSolved` → `Door.UnlockWithKey`. Tentar a porta trancada posiciona o `CameraPoint` do puzzle na frente da fechadura, do lado do player (`lockCameraDistance`), e abre o inventário em modo puzzle. Sem dica em texto. O progresso do puzzle é salvo pela sessão, então **porta de chave destrancada continua destrancada ao carregar**. Sem `keyLock`, a `Door` ainda aceita o modo antigo (chave usada sozinha com `key`).
- Fechaduras na cor da chave (placeholder até ter modelo): `KeyMetals` no `HouseBuilder` (latão dourado, ferro cinza-escuro, cadeado vermelho), material metálico liso `HouseMaterials.GetMetal` (`Materials/House/M_House_Metal_<Chave>`). A porta de saída ganhou um cadeado (bloco filho da folha) e a câmera do puzzle mira nele.
- Ferrolho salvo (não testado): a `Door` com `UniqueId` grava o destrancamento em `GameSession.SetPuzzleProgress` e lê no `Awake`. O gerador põe `UniqueId` nas portas com ferrolho.

Parte 4b feita (não testada): **gaveta e cofre com código**.
- `Puzzle/CombinationLock.cs`: código numérico (`code`, um dial por dígito). Interagir leva a câmera do puzzle (`PuzzleCameraRig`) ao `cameraPoint`, pausa o jogo e mostra os dials (tela própria, criada por código): esquerda/direita escolhe, cima/baixo gira, Confirm tenta (errado pisca vermelho), Cancel sai. Ações `Inventory/Navigate|Confirm|Cancel` do projeto. Progresso salvo pela sessão (`GameSession.SetPuzzleProgress`, como o `PuzzleObject`); eventos `onSolved` / `onRestoredSolved`. `CombinationLock.BlocksInput` bloqueia inventário, interação e pausa enquanto aberto (uma linha em `InventoryUI`, `PlayerInteractor` e `PauseMenu`).
- `World/OpenMotion.cs`: `Open()` anima até a pose aberta (offset/rotação locais), `SnapOpen()` direto.
- `World/ExamineText.cs`: objeto examinável que mostra um texto (`WorldMessage`, 5 s). Usado nas pistas.
- Gerador (`BuildProps`, grupo `Level/Props`): mesa no escritório com gaveta (código **317**, pista no quadro da sala de estar), Iron Key dentro; cofre no quarto do casal (código **0429**, "04" no desenho do quarto da criança e "29" na foto da mesa de costura), Padlock Key dentro. As chaves escondidas começam inativas e aparecem no `onSolved` (e no `onRestoredSolved`). Chaves agora são caixinhas de 0,15 m.

Parte 4c feita (não testada): **saída e Ato 4**.
- Portas falsas (frente e saída) agora ficam na face de **dentro** da parede (`BuildFakeDoor`). Frente: `ExamineText` ("jammed"). Saída: `PuzzleObject` pedindo a Padlock Key (consumida), câmera dentro da cozinha; `onSolved` → `UI/EscapeScreen.Show()`: fecha o inventário, pausa, fade para preto, "You escaped." + tempo (`GameSession.PlayTime`), Confirm carrega `MainMenu`.
- `World/ItemTrigger.cs`: dispara uma vez quando um item entra no inventário (checa `Inventory.CountOf` a cada 0,25 s), salvo como puzzle; `onTriggered` / `onRestored`.
- Gerador (`PlaceAct4Hollows`): raiz `Act4Enemies` com `ItemTrigger` (Padlock Key) e 4 Hollows inativos no caminho de volta (corredor de cima, corredor de serviço, cozinha, hall), ativados pelo gatilho. Refeito a cada Build House.
- `UI/ModalScreens.BlocksInput` (tela de código + tela final) é a checagem única em `InventoryUI`, `PlayerInteractor` e `PauseMenu`.
- Texto das telas criadas por código usa a fonte do jogo (`UI/HUD/GameFont.Apply`, copiada das dicas do inventário, como o `AmmoHUD`).

Com isso o caminho crítico inteiro existe (testado: dá para sair). Textos para o jogador em português.

Parte 5a feita (não testada): **inimigos e itens** (tabelas no topo do `HouseBuilder`).
- **Posicionar à mão:** `HouseItems`, `Enemies` e `Act4Enemies` são raízes fora do `Level` e o Build House **mantém** essas raízes se já existirem (só refaz o `Level`). Arrastar itens e Hollows na cena é o jeito normal de ajustar. **Tools > Amidst Doubts > Reset House Items and Enemies** recria as três a partir das tabelas. As chaves escondidas (gaveta, cofre) fazem parte da casa (`Level/Props`, inativas até resolver).
- `HollowSpawns` (cômodo, x, z, direção): 6 Hollows no início (estar, jantar, despensa, escritório, banheiro de cima, costura) sob `Enemies`. Mais os 4 do Ato 4 = 10.
- `ItemPickups` (prefab de `Prefabs/Items/World`, cômodo, x, z, quantidade): balas 15 cozinha, 10 safe room 1, 15 escritório, 10 quarto da criança (50 + 12 no pente; ~8 tiros por Hollow = 7 a 8 mortes de 10); ervas no lavabo, jantar e corredor de cima; soro na safe room 2; tinta 2 na safe room 1 e 1 na safe room 2. Ficam em `HouseItems` (fora do Level).
- `SafeRoomProps`: `SavePoint` (mesa + diário + velas) e `ItemBox` nas duas safe rooms, dentro de `Level/Props` (o NavMesh contorna).
- `PlaceOnFloor` apoia cada prefab no chão pela base dos renderers (os pivôs variam entre modelos).
- `World/ItemGlint.cs` (não testado): brilho estilo RE nos itens do chão. Uma estrela (textura desenhada por código, `SpriteRenderer` virado para a câmera) cresce, gira e some em cima do item a cada 2,2 a 3,6 s, fora de sincronia entre itens; paredes escondem. Adicionado sozinho a todo `TestItem` (inclusive inativos) quando uma cena carrega (`RuntimeInitializeOnLoadMethod` + `sceneLoaded`), sem mexer nos prefabs. Itens largados pelo jogador (criados em jogo) ainda não brilham.
- Balanço de referência: pistola 10 de dano, cabeça ×5 com 300 de vida = 6 tiros na cabeça; perna 50 = 5 tiros; pente 12; player 5 vidas.

Próximo: combinação (gaveta), cofre, gatilho do Ato 4, saída com a 🔑 Cadeado.
