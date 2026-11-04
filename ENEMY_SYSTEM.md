# Sistema de Inimigos, Zonas e Salas

Documento de design e status do sistema de inimigos do Amidst Doubts. Branch: `feature/enemy-ai`.

## Convenções

- Nomes no código, arquivos e mensagens de commit em inglês.
- Sem namespaces, sem asmdef, `[SerializeField]` em campos privados (dados de ScriptableObject podem ser `public`), separadores `// ====` para seções, comentários curtos em inglês.
- Implementação por partes pequenas, cada uma testada no `_Sandbox` antes da próxima.
- Checar compilação sem abrir a Unity: copiar o `Assembly-CSharp.csproj` para uma pasta temporária, remover os `<Compile Include>`, tornar absolutos os `HintPath` de `Library/`, adicionar `<Compile Include="<projeto>/Assets/**/*.cs" />` e rodar `dotnet build`.

---

## 1. Conceitos

- **Map → Zones → Rooms.** Toda sala é fechada por paredes (até as áreas abertas).
- **Room**: unidade básica de espaço. **Zone**: agrupamento de rooms. Uma room pertence a exatamente uma zone.
- **Passage**: toda ligação entre rooms (porta, portão, duto, vão aberto). São as passagens que **separam** as rooms.
- Duas camadas distintas:
  - **Movimento**: NavMesh da Unity. O inimigo sempre anda na NavMesh.
  - **Classificação**: "em qual room/zone está este ponto?". Só consulta, não move ninguém.

  Por isso pequenos buracos ou sobreposições de geometria não afetam o movimento.

## 2. Como as rooms são definidas (o designer não desenha volumes)

- Cada `Passage` tem um `NavMeshModifierVolume` (área *Not Walkable*) que corta uma faixa do chão embaixo dela, e um `NavMeshLink` atravessando o corte. Resultado: na NavMesh as rooms são **regiões desconectadas**, e os links das passagens são a única ligação entre elas.
- O designer coloca um componente `Room` (semente) em cada sala. O ponto-semente é o centro do chão da sala; em sala irregular (L/U, onde o centro cai fora do chão), um filho `Seed` define o ponto manualmente.
- **Bake de salas** (`Editor/MapBaker.cs`, feito):
  1. `NavMesh.CalculateTriangulation()` → vértices, índices, áreas.
  2. Soldar vértices por posição (os tiles duplicam vértices) e montar a adjacência dos triângulos por arestas compartilhadas.
  3. Para cada semente: achar o triângulo mais próximo (`NavMesh.SamplePosition`) e fazer flood fill pela adjacência. Como as passagens cortam o chão, o flood para sozinho nelas. Tudo que foi alcançado pertence àquela room.
  4. Gerar uma **tabela de consulta** posição → room (grid XZ, célula ~0.5 m, cada célula guarda a altura do chão, então vários andares/escadas funcionam). Fica num asset `RoomMapData` ao lado da cena (`Scenes/<cena>/RoomMap-<objeto>.asset`), fora do `.unity`. Não usar `MeshCollider` trigger: não-convexo não funciona como trigger.
  5. Resolver cada `Passage`: em qual room cai `SideA` e `SideB` → aresta do **grafo de salas** (nós = rooms, arestas = passages).
  6. A passage é **fronteira** se `room(SideA).Zone != room(SideB).Zone`. Fronteira é detectada automaticamente, nunca configurada à mão.
  7. Salvar o resultado (ScriptableObject `RoomGraph` ou dado serializado no `Map`).
- Rebake sempre total (rápido, de milissegundos a menos de 1 s). O botão **Bake Map** encadeia: bake da NavMesh → bake de salas → validação.
- **Validação** (avisos na Scene e no Console):
  - chão sem room (faltou semente), em vermelho;
  - duas sementes na mesma região (faltou passagem separando);
  - passage com lado fora da NavMesh ou sem link;
  - inimigo com `HomeRoom` fora do território.
- **Gizmos** (feito): chão pintado por zona (cor da zona, hue e brilho variam por room), nome da room/zone flutuando, grafo desenhado como linha de room a room passando por um círculo na passagem (branca = interna, magenta grossa com "BORDER" = fronteira), chão sem room em vermelho. A fazer na Parte 4: ao selecionar um inimigo, rooms do território dele acesas, resto apagado, marcador na `HomeRoom`.
- **Consulta** `Map.GetRoomAt(posição)`:
  1. Se a posição está dentro da área de uma passagem (entre os lados, dentro da largura do link), a própria passagem decide: room do lado da linha do meio (`Passage.TryGetSide`). Troca exata no meio da porta.
  2. Senão, célula mais próxima (distância real ao centro da célula) num raio de 2 células (1 m), aceitando só células de -0.5 m a 2.5 m abaixo da posição. Cobre a margem das paredes.
  3. Nada encontrado → `null`; o `RoomTracker` mantém a última room conhecida.

## 3. Hierarquia de cena

Os componentes `Map`, `Zone` e `Room` vão nos próprios grupos da hierarquia (`Map` no `Level`; `Room` está no prefab `Prefabs/Level/Rooms/Room`, então toda sala criada com ele já vem marcada):

```
Level                     (NavMeshSurface: Collect Objects = Current Object Hierarchy,
│                                          Use Geometry = Physics Colliders)
├─ Zone_A                 (Zone)
│  ├─ Kitchen             (Room: Floor, paredes exclusivas, Ceiling, Props; Seed opcional)
│  ├─ LivingRoom          (Room)
│  └─ Connections         (portas/paredes compartilhadas entre rooms da Zone_A, só organização)
├─ Zone_B
│  └─ ...
└─ ZoneConnections        (passagens entre zonas, só organização)
```

- A posição na Hierarchy **não** define a qual room uma porta pertence; isso vem do bake (lados `SideA`/`SideB`).
- O chão de cada room vai até o centro da parede, para rooms vizinhas se encontrarem embaixo da parede/porta.
- Tetos: prefab `Ceiling` com `NavMeshModifier` (*Mode = Remove Object*) embutido.
- Player e inimigos ficam **fora** do `Level`.
- **Toda divisa entre zonas precisa de um objeto Passage** (Door ou Open Passage), mesmo em corredor aberto. Sem ele, as rooms se fundem numa região só.
- Usar sempre o botão **Bake Map** do componente `Map` (ou **Tools > Amidst Doubts > Bake Map**), não o Bake do NavMeshSurface: ele refaz a NavMesh substituindo o asset antigo, refaz as rooms e valida. Depois salvar a cena (Ctrl+S); senão a Unity pode criar novos `NavMesh-Level N.asset`.
- Raio do agente Humanoid no projeto: **0.2** (em *Navigation > Agents*).

## 4. Passagens: permissão e travessia

- **Tamanho não decide quem passa.** Uma NavMesh só (agent Humanoid); toda passagem é link, e o link ignora altura.
- Permissão configurada na `Passage`: requisito de capacidade opcional (`EnemyCapabilities`) + lista de **bloqueados** ou de **permitidos exclusivos** (por `EnemyData`).
- `TraversalType` (`Walk`/`Crouch`/`Crawl`) só escolhe a animação. Duto = link entrada→saída percorrido por um caminho desenhado.
- Links de fronteira recebem a NavMesh area **`ZoneBorder`**: uma área só no projeto todo, nunca uma por zona (limite de 32 áreas).

## 5. Portas

- Abrem e fecham sozinhas. O player abre chegando perto. Fechada = trancada **só para inimigos**.
- Inimigo com capacidade `OpenDoors` abre como o player (`Door.Hold`).
- Vida da porta via `IBashable` (separado de `IDamageable`, para o tiro não abrir porta). O dano vem de `EnemyData.doorDamage` (inimigo forte = menos batidas). Vida 0 → porta forçada a abrir, fecha depois e restaura a vida ao começar a fechar. **Nunca quebra.**
- Só um inimigo bate por vez (`TryStartBashing`).
- Inimigo **sem permissão** de cruzar aquela passagem: anima a batida, mas o dano é 0; bate até desistir.

## 6. Território do inimigo

- `TerritoryMode`:
  - **Zone** (padrão, automático): zona da room onde nasceu. `areaMask` **sem** `ZoneBorder`, então a NavMesh nunca traça caminho atravessando a fronteira; um caminho para o player em outra zona vira parcial e termina na borda.
  - **Room** (exceção, manual): uma room só. `areaMask` sem `ZoneBorder` + destino checado contra o território + travessia de link que sai da room é negada.
  - **Zones** (manual, lista): `areaMask` **com** `ZoneBorder` + na travessia checa se a zona do outro lado está na lista. "Livre total" = lista com todas as zonas.
- Checagem central: `Territory.Contains(point)`, usando a tabela de consulta.
- **HomeRoom**: automática (room de spawn) ou manual. O inimigo volta para casa quando passa `loseInterestTime` sem estímulo ou o player fica a mais de **30 m** (configurável; o grafo também permite medir em "salas de distância").
- **PassageHistory** (central, do player): cada `Passage` registra quando o **player** a cruza (passage, fromRoom, toRoom) e guarda os últimos N cruzamentos.
- **RoomTracker** (player e inimigos): mantém a room atual e a última room conhecida (para trechos sem room).
- **Comportamento bloqueado**: se o player saiu do território, o inimigo pergunta ao `PassageHistory` qual é a passagem mais recente que **sai do território dele**, vai até o lado dela que fica dentro do território (`Passage.GetNearestSide`) e:
  - porta → bate (dano 0 se não tem permissão);
  - vão aberto → fica parado na borda.

  Depois de um tempo, volta para a `HomeRoom`.

## 7. Ativação

- `RoomActivation`: rooms a até **N** passos do player no grafo ficam ativas (N configurável, padrão **2**). Fora disso, IA, luzes e áudio dormem.
- Inimigo que dorme fora da `HomeRoom` é **teleportado** para casa.
- Streaming por zona (cenas aditivas) fica para muito depois.

---

## Status

### Feito e testado

| Parte | Conteúdo |
|---|---|
| 1. Portas e passagens | `IBashable`, `Passage`, `Door`, menu **GameObject > Amidst Doubts > Door / Open Passage** |
| 2. Hollow | `EnemyData`, `EnemyVision`, `EnemyBrain`, `EnemyHealth`, `PlayerHealth`, menu **Enemy (Capsule)**, `HollowData`, prefab `Hollow` |
| Player e mapa | Tiro e mira restaurados (tinham sumido no merge do inventário), sensibilidade pelo Inspector, speed 4, ProBuilder, kit de prefabs de parede/porta/sala, mapa do `_Sandbox` |
| 3. Salas e zonas | `Map`, `Zone`, `Room`, `RoomMapData`, `RoomTracker`, `MapBaker` (+ botão no Inspector do `Map`), `Passage.TryGetSide`. Testado: contagem de rooms, rooms em andares sobrepostos, troca de room pela porta, encostado na parede, fronteira (`1 zone borders`), validação de porta faltando, room sem `Room` e ilha sem room |

Detalhes do código:

- `Combat/IBashable.cs`: `TryStartBashing(Object)`, `StopBashing(Object)`, `Bash(Object basher, float damage)`.
- `World/Passage.cs`: `[RequireComponent(NavMeshLink)]`; `sideA`/`sideB`; `TraversalType`; `virtual IsOpen` (true); `Link`; `GetNearestSide(pos)`; `GetOppositeSide(side)`; gizmo.
- `World/Door.cs` (`Passage`, `IBashable`): `hinge`, `openAngle`, `rotateSpeed`, `closeDelay`, `maxHealth`; `Hold(Object)`/`Release(Object)` mantêm aberta; trigger detecta `GetComponentInParent<PlayerController>()` (o player não tem tag); `IsOpen` = totalmente aberta; context menu **Debug: Bash 10** (só em Play).
- `Editor/LevelObjectsMenu.cs`: porta 1.2 × 2.2, lados a 1 m do centro (raio 0.5 do agente), corte de 0.4 de profundidade.
- `ScriptableObjects/EnemyData.cs`: `maxHealth`, `moveSpeed`, `viewDistance`, `viewAngle`, `eyeHeight` (a partir do pé), `loseInterestTime`, `attackRange`/`attackDamage`/`attackCooldown`, `doorDamage`, `bashCooldown`, `bashGiveUpTime`, `capabilities` (`[Flags] EnemyCapabilities`: `OpenDoors`); `Can(cap)`.
- `AI/EnemyVision.cs`: cone + raycast; aceita acerto em filhos do alvo; gizmo.
- `AI/EnemyBrain.cs`: estados `Idle`/`Chase`/`Attack`/`Return`; `autoTraverseOffMeshLink = false`; coroutine `TraverseLink()` pega a `Door` do `link.owner`, abre (`OpenDoors`) ou bate até abrir/desistir, `Hold` durante a travessia, `CompleteOffMeshLink`, `Release`. Hoje "casa" = posição de spawn (vira `HomeRoom` na Parte 4). Usa o `CharacterController` do player como alvo (o prefab também tem um `CapsuleCollider` desativado).
- `AI/EnemyHealth.cs`, `Units/Player/PlayerHealth.cs`: `IDamageable`; ainda sem game over.
- `Editor/EnemyMenu.cs`: cápsula com `NavMeshAgent` (`baseOffset` 1) e o primeiro `EnemyData` do projeto.
- Assets: `Data/Enemies/HollowData.asset`, `Prefabs/Units/Hollow.prefab`, `Prefabs/Level/` (Walls: `Wall2`, `Wall10`, `WallDoor`; Rooms: `Room`).

- `World/Zone.cs`: só marca a zona; `color` (aleatória ao adicionar) para os gizmos.
- `World/Room.cs`: `seed` opcional (Transform); `GetSeedPoint()` = seed ou centro dos colliders não-trigger da room; `Zone` = `GetComponentInParent<Zone>()` (cacheado só em Play).
- `World/Map.cs`: no `Level`. `Map.Instance`; `GetRoomAt(pos)`; `GetConnections(room)`; `Rooms`; `Connections` (`RoomConnection`: `passage`, `roomA` = lado A, `roomB` = lado B, `IsBorder`, `GetOtherRoom`); `cellSize` (0.5); `showRooms`.
- `World/RoomMapData.cs`: ScriptableObject com `cellSize` e a lista de `RoomCell` (`x`, `z`, `y`, `room`; `room` -1 = chão sem room).
- `World/RoomTracker.cs`: checa a room a cada `checkInterval` (0.2 s; 0.05 no player dá troca mais precisa); `CurrentRoom`, `CurrentZone`, evento `RoomChanged(anterior, nova)`; `showDebug` mostra a room na tela.
- `Editor/MapBaker.cs`: `NavMeshAssetManager.StartBakingSurfaces` (assíncrono) → `BakeRooms`: `NavMesh.CalculateTriangulation`, solda vértices, vizinhança por vértice compartilhado, flood por room, grid, conexões pelos lados das passagens, validação no Console (com resumo `X rooms, Y connections (Z zone borders), E errors, W warnings`). `MapEditor` põe o botão **Bake Map** no Inspector do `Map`.

**Hollow** (único inimigo por enquanto; Crawler e Victor ficam para depois): cápsula, não patrulha, detecta por cone de visão, persegue, arromba porta e ataca.

### Falta confirmar da Parte 3

- Troca de room exatamente no meio da porta (`Passage.TryGetSide`), entrou no último commit sem teste.
- Linhas do grafo (branca/magenta) visíveis depois da mudança no desenho.

### Próximas partes

| Parte | Conteúdo |
|---|---|
| **4. Território** ← próxima | Seção 6 + permissões da seção 4 + dano 0 em porta proibida + área `ZoneBorder` no link das passagens de fronteira (definida no bake) + realce do território ao selecionar um inimigo. O `EnemyBrain` troca "posição de spawn" por `HomeRoom` |
| 5. Ativação | Seção 7 (usa `Map.GetConnections` para andar no grafo) |

### Pendências

- Largura/altura configuráveis em `Door`/`Passage` (portão, duto) + `TraversalType` com animação.
- Game over quando o player morre.
- PR `feature/enemy-ai` → `develop`.

### Em aberto

- Percepção além da visão (audição, reagir a tiro).
- Patrulha.
- Animações do Hollow.
