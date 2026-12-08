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
  - NavMesh passando por dentro de collider sólido (parede fora do `Map`, sem collider no bake ou criada depois): `CheckNavMeshInsideColliders` amostra os triângulos (cápsula de 0.3 a 1.6 m acima do chão) e acusa um erro por objeto, clicável. Ignora agentes, player, portas e rigidbodies.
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
- Player e inimigos ficam **fora** do `Level` (sem pai ou num grupo `Enemies` na raiz); a room vem da posição, não da hierarquia.
- **Um `Map` só por cena**, com um único `NavMeshSurface`. O bake de rooms lê a NavMesh inteira da cena, então um segundo `Map` marca o chão do primeiro como sem room. Partes extras do nível (ex.: `Level2`) vão como filhos do `Level`, sem `Map`/`NavMeshSurface` próprios. O Bake Map recusa e o Play acusa erro quando há mais de um.
- **Toda divisa entre zonas precisa de um objeto Passage** (Door ou Open Passage), mesmo em corredor aberto. Sem ele, as rooms se fundem numa região só.
- Usar sempre o botão **Bake Map** do componente `Map` (ou **Tools > Amidst Doubts > Bake Map**), não o Bake do NavMeshSurface: ele refaz a NavMesh substituindo o asset antigo, refaz as rooms e valida. Depois salvar a cena (Ctrl+S); senão a Unity pode criar novos `NavMesh-Level N.asset`.
- Raio do agente Humanoid no projeto: **0.6** (em *Navigation > Agents*), um pouco maior que o corpo do Hollow (cápsula e `NavMeshAgent` com raio 0.5). Com 0.2 o corpo entrava 0.3 m nas paredes. Na travessia de porta, entrada e saída ficam dentro do vão livre (`largura do link - raio - 0.05`), alinhando na entrada antes de cruzar reto.

## 4. Passagens: permissão e travessia

- **Tamanho não decide quem passa.** Uma NavMesh só (agent Humanoid); toda passagem é link, e o link ignora altura.
- Permissão configurada na `Passage`: requisito de capacidade opcional (`EnemyCapabilities`) + lista de **bloqueados** ou de **permitidos exclusivos** (por `EnemyData`).
- `TraversalType` (`Walk`/`Crouch`/`Crawl`) só escolhe a animação. Duto = link entrada→saída percorrido por um caminho desenhado.
- Links de fronteira recebem a NavMesh area **`ZoneBorder`**: uma área só no projeto todo, nunca uma por zona (limite de 32 áreas).

## 5. Portas

Modelo inspirado nas portas do **Resident Evil 7**.

- Abrem sempre **para longe de quem abre** (lado calculado pela posição do player/inimigo em relação à porta).
- **Botão de interação** (mirando na porta, a até `interactDistance` do centro **ou da folha**; não exige mais estar no trigger, que deixava fechar só pelo lado de onde se abriu): fechada → abre uma fresta (`peekAngle`, 25°); entreaberta (fresta, empurrada, fechando) → abre de vez; toda aberta/abrindo → fecha direto (`Close`, que reseta a vida).
- **Andando contra ela** a porta abre **só o quanto o player empurra** (não existe mais ponto em que ela abre sozinha). Duas zonas em volta do player calculadas pela porta (sem collider, por ângulo/distância da dobradiça, olhando 2 frames à frente pela velocidade que o player *quer* andar — `PlayerController.DesiredVelocity`): **limite** = raio + `skinWidth` do CharacterController + meia espessura da folha (medida no collider) — a folha nunca entra; **ímã** = limite + `pushClearance` — a folha pode entrar e é empurrada para fora suavemente em `pushSoftness` segundos. O player fica `pushSlowdown`% mais lento **só enquanto empurra a folha** (porta já aberta não deixa ninguém lento), e volta ao normal em `pushSlowdownRecovery` segundos. Empurrada até o fim conta como toda aberta.
- **A folha em movimento empurra quem estiver na frente** (`SweepBodies`), abrindo ou fechando, e o empurrão é **igual para player e inimigo**: o mais curto entre girar o corpo junto com a folha (no meio do arco: para trás / através do vão) e deslizar para fora da ponta (na beirada do raio: para o lado). Player via `PlayerController.PushBy` (CharacterController, colide com paredes); inimigo via `EnemyBrain.PushedByDoor` (cancela a travessia, solta a porta, acha um ponto da NavMesh do lado para onde foi empurrado, já que o chão do vão é cortado, e **desliza até lá** a `doorShoveSpeed` (2.5 m/s, no `EnemyBrain`) com `agent.updatePosition` desligado, só na horizontal, com um destino só por empurrão e no máximo 1 s; chegando, `Warp` e refaz o caminho. Antes era teleporte. Se não acha onde cair, não mexe nele). **Quem está segurando a porta (`holders`) nunca é empurrado por ela**: a folha só encosta. E inimigo (`Hold`, porta forçada) **abre para longe de si quando a porta está fechada**. Se ela **já está entreaberta ou abrindo** (o player abriu): batendo, a pancada não tira vida, empurra a porta até abrir toda **para o lado em que ela já vai**; segurando, faz o mesmo sem entrar em `holders` (a folha pode empurrá-lo para fora do caminho) e segura quando voltar para atravessar com ela aberta (`OpeningToward`). Antes a porta invertia: fechava e abria para o lado do player. **Folha fechando e inimigo**: quem **ainda não passou do meio** da porta (plano Z local = 0; `EnemyBrain.HasCrossedMiddle` compara o lado atual com o lado do `startPos` do link que ele está atravessando; quem não está atravessando conta como não passou) é **empurrado de volta para o lado dele** (`Door.PushOut`: do lado para onde a folha abriu, sai pela ponta, para longe da dobradiça; do outro lado, reto para longe da porta). Quem **já passou do meio** não é empurrado: a folha encosta e volta a fechar conforme ele sai; se for quem está **atravessando a porta** (`holders`), ele **força a porta de volta** (abre para longe de si) e segue. Antes do meio, mesmo quem atravessa é empurrado para fora (cancela a travessia). Todo empurrão em inimigo leva +15 cm (`EnemyShoveExtra`): empurrões de milímetros a cada frame paravam e reassentavam o Hollow sem parar (travado, piscando no chão). (Antes, o empurrão cortava a travessia no meio sem ter onde cair e o zumbi ficava preso no vão, travando a porta e afundando no chão.) Corpo que não pode ser movido (parede atrás) **para a folha** no contato.
- **Fechar não desiste** (`closePending`): `Close()` marca a intenção de fechar. Se o ímã segura a folha porque o player está no caminho, o alvo continua 0 (o player não fica lento por estar parado ali) e a porta volta a fechar quando ele sai. A intenção some quando a porta fecha de vez, ou quando é aberta de novo (E, inimigo, ou empurrada até abrir toda).
- **Travessia confere a porta a cada passo** (`EnemyBrain.CrossDoorway`): se fecharem a porta (`Door.StaysOpen` falso) antes de ele passar do meio, para, solta a porta e volta a abrir/bater desse lado; depois do meio, força a porta aberta de novo (`Hold`) e segue. Antes andava reto e atravessava uma porta fechada que nunca encostou nele. **Porta fechada na cara**: interrompido antes do meio, ou empurrado para trás por uma folha fechando, ele lembra daquela porta por `ShutOutMemory` (8 s): espera ela terminar de fechar (até 1.5 s) e **bate até arrombar** em vez de abrir (antes reabria na hora e a porta nunca ficava fechada).
- **Folha no NavMesh** (`carveLeaf`, ligado): no `Awake` a porta põe um `NavMeshObstacle` (Box, do tamanho do BoxCollider da folha, carving só parada, `carveDelay` 0.2 s), **ligado com a folha parada em qualquer ângulo (menos fechada) e sem inimigo perto o bastante para ficar sem chão** (`UpdateCarving`, `EnemyHuggingLeaf`: centro a menos de raio do corpo + meia espessura + `enemyClearance` + 0.1 m da folha). Assim os inimigos contornam a folha pela ponta. O recorte (folha + raio do agente) já tirou o chão de baixo de Hollow encostado (fora do NavMesh, travado, subindo/descendo), por isso a checagem. **Rede de segurança no motor**: `EnemyMotor.AvoidDoorLeaves` testa uma esfera à frente de cada passo e, se bater numa folha de porta, anda até ela e desliza ao longo dela, para os momentos em que a folha não está recortada.
- **Ímã do inimigo** (`enemyClearance`, 0.1 m): a folha mantém essa folga do corpo do inimigo, tanto quando para nele quanto quando empurra.
- **Fechamento sozinho**: porta aberta/forçada por inimigo (`Hold`, vida 0) sempre fecha sozinha; porta aberta pelo player só se `autoClose` estiver ligado (desligado por padrão). O delay conta mesmo com o player no caminho; a folha fecha até ele e é o ímã do empurrão (`UpdatePush`) que a segura afastada, exceto na **ponta do raio**: se tirar o player pela ponta custa até `closePushTolerance` (0.3 m), o ímã não age e a varredura empurra ele **sempre pela ponta** (girar junto com a folha carregaria ele até o vão e travaria a porta) (ela fica parada ali e tenta fechar de novo depois de outro `closeDelay`). Antes, o delay só contava com o player fora do caminho (`PlayerInSwingPath`, conta exata: centro dentro do leque entre a porta fechada e o ângulo atual, ou corpo encostando na linha da porta fechada); a função continua no código e ainda pinta o gizmo. Com a porta selecionada, o gizmo laranja mostra esse leque (vermelho em Play quando o player está nele). O trigger só serve para achar o player se ele nascer depois do `Start`.
- `playerCanOpen` desligado = só inimigos abrem. Fechada = trancada **só para inimigos**.
- Inimigo com capacidade `OpenDoors` abre como o player (`Door.Hold`).
- Vida da porta via `IBashable` (separado de `IDamageable`, para o tiro não abrir porta). O dano vem de `EnemyData.doorDamage` (inimigo forte = menos batidas). Vida 0 → porta forçada a abrir, fecha depois e restaura a vida ao começar a fechar. **Nunca quebra.**
- Só um inimigo bate por vez (`TryStartBashing`).
- Inimigo **sem permissão** de cruzar aquela passagem: anima a batida, mas o dano é 0; bate até desistir.

## 6. Território do inimigo

- `TerritoryMode`:
  - **Zone** (padrão, automático): zona da room onde nasceu. `areaMask` **sem** `ZoneBorder`, então a NavMesh nunca traça caminho atravessando a fronteira; um caminho para o player em outra zona vira parcial e termina na borda.
  - **Room** (exceção, manual): uma room só. `areaMask` sem `ZoneBorder` + destino checado contra o território + travessia de link que sai da room é negada.
  - **Zones** (manual, lista): `areaMask` **com** `ZoneBorder` + na travessia checa se a zona do outro lado está na lista. "Livre total" = lista com todas as zonas.
- Exceções (qualquer modo): `extraRooms` (liberadas mesmo fora da área do modo) e `blockedRooms` (proibidas mesmo dentro; vencem tudo). Ex.: duas zonas menos uma sala, ou uma zona mais uma sala da vizinha.
- Checagem central: `EnemyTerritory.Contains(room/point)`, usando a tabela de consulta.
- Movimento entre rooms segue o **grafo de salas** (`Map.FindRoute`), só por rooms permitidas; a NavMesh só anda dentro de uma room e cruza um link por vez. A `ZoneBorder` fica como reforço na escala de zona. Antes de cruzar um link, checa a room do outro lado.
- O território só impede de **sair**: inimigo fora dele (spawn fora, empurrado) pode atravessar qualquer room não bloqueada para voltar.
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

### Onde paramos

- Branch `feature/enemy-ai`. Partes 1 a 4c feitas e testadas.
- **Falta testar**, nesta ordem:
  1. **Portas no modelo RE7** (seção 5, reescrita): E fechada → fresta; E de novo → abre de vez; E aberta → fecha direto; empurrar andando abre só o quanto empurra; a folha empurra player e inimigo (no meio do arco para trás/através, na ponta para o lado; parede atrás → folha para). Roteiro: fresta e abrir de vez; fechar parado no vão (empurrado para trás); fechar parado na ponta do raio (empurrado para o lado); fechar com parede atrás do player (folha para); empurrar devagar e soltar no meio; E com o Hollow no vão; porta forçada pelo Hollow fecha sozinha, aberta pelo player não (`autoClose` desligado).
  2. **4d** (`PassageHistory` + estado `Blocked`): `Passage History` no Player com `Log Crossings`; `Show Debug` no Hollow; sair da zona pela porta `BORDER` e fechar → `Blocked`, vai até a porta por onde o player saiu e bate sem cruzar; andar mais rooms → continua na mesma porta; 8 s → volta para casa; voltar ao território → `Chase`; porta proibida → `bashed for 0`.
  3. ~~Raio do agente~~: paredes checadas (bake sem erro, NavMesh não passa por parede). Bake atual com Humanoid 0.45; agente do Hollow 0.5.
  4. **6a Search** (ver tabela da Parte 6): perder o player → vai ao último ponto, olha em volta (`LOOK`), segue a porta por onde ele saiu em até 3 s, checa 2 rooms, volta para casa.
  5. **6c.1 Motor**: antes, adicionar o componente `Enemy Motor` no prefab `Hollow` (senão é criado em runtime com os valores padrão). Hollow vira devagar e com atraso, anda só para frente, abre curvas, para e gira se o caminho está muito de lado; atravessa portas; não atravessa paredes; ataque só de frente. **Risco principal:** o motor deixa o agent com `isStopped = true` e anda por `agent.Move`; se o Hollow parar na frente da porta sem entrar no link (`isOnOffMeshLink` nunca fica verdadeiro), plano B: `updatePosition = false` e sincronizar `agent.nextPosition`, ou detectar a chegada no início do link (`nextOffMeshLinkData`) e liberar o agent só nesse trecho.
- Em andamento: **Parte 6 (IA mais esperta, Hollow lento como zumbi)**. 6a Search e 6c.1 Motor feitos, falta testar; depois 6c.2 cambaleio, 6c.3 root motion (6b Hearing feita, ver abaixo).
- **Parte 7 (dano localizado)**: 7a, 7b e 7d testadas (7d aprovada). 7c: a queda agora é procedural (camada Stand, ver ANIMATION_SYSTEM.md, Parte 3); falta confirmar o teste completo (queda → rastejar, `crawlClipSpeed`, ataque curto, queda na porta). O clip `zombie walk` não é mais usado.
- **Trabalho ativo: Parte E (ataque estilo RE2)**, ver ANIMATION_SYSTEM.md seção "Parte E". E1 (fases, desvio) e E2 (clip `zombie attack` só da cintura para cima) testadas; E3 (ritmo por indivíduo e por ataque, rosnado) testada; E4 (agarrada com animação de mordida, um E solta, sem E segura até o fim da mordida) feita, falta testar (rodar **Setup Hollow Animator**). Depois: ataque rastejando (`zombie biting`).
- Ideia combinada (não começada): menu **Tools > Amidst Doubts > Build Test House** que monta uma casa com os prefabs greybox (`Floor`, `Wall2`, `Wall10`, `WallDoor`, `Room`, portas pelo código do menu Door) já na hierarquia `Level`/`Map`/`Zone_*`/rooms/`Connections`, com Passage em toda divisa de zona; o usuário passa a planta (cômodos, tamanhos, ligações, andares) e ajusta/decora depois. Não achei prefab `Ceiling` em `Prefabs/Level` (citado na seção 3).
- **Portas e corpo: revisão testada e aprovada** ("bem satisfatório"), detalhes na seção 5: slow só empurrando; fechar não desiste; ponta do raio empurra o player; inimigo antes do meio é empurrado para fora (com +15 cm), depois do meio força a porta se estiver atravessando; empurrão desliza em vez de teleportar; folha recortada do NavMesh parada em qualquer ângulo; motor desliza ao longo de folhas; E pelo lado para onde a porta abriu. Ainda pode aparecer, raramente, um Hollow atravessando a folha: anotar a situação (perseguindo, voltando, atacando, atravessando). **Ataque e porta** (testado): a investida para em qualquer coisa sólida à frente (`ClearDistance`, esfera na altura da cintura, ignora corpos), já que folha entreaberta não está no NavMesh; o golpe/agarrão não acerta com algo sólido entre o peito do Hollow e o player (`SolidBetweenPlayer`). **Player empurra inimigo** (testado): andando contra um inimigo, `PlayerController.OnControllerColliderHit` chama `EnemyBrain.PushedByPlayer` (`agent.Move`, fica no NavMesh) a `enemyPushSpeed` (1 m/s) × o quanto o player vai na direção dele; ignorado enquanto o inimigo atravessa uma passagem.
- **Parte 6b, audição e memória (feita, falta testar):**
  - **Memória** (`EnemyData.trackingTime`, 1.5 s): depois de perder o player de vista o cérebro continua usando a posição real dele (atualiza `lastKnownPosition` e `lastSeenTime`) por esse tempo; ouvir o player ou levar tiro renova. `SeesPlayer` continua sendo só a visão (cabeça, ataque).
  - **Audição**: `AI/Noise.cs` (`Noise.Emit(posição, raio)` → `EnemyBrain.Hear` de todos). Ouve se a distância ≤ raio × `hearing` (1); com algo sólido no meio (parede, folha de porta; corpos não contam) só até `hearingThroughWalls` (0.5) do raio. Barulhos: passos no `PlayerController` (a cada `stepLength` 0.7 m andado; `walkNoise` 4 m, `sprintNoise` 10 m; também só no mesmo cômodo) e tiro no `PlayerShooting` (`shotNoise` 25 m, **só ouvido no mesmo cômodo do tiro** com `shotHeardInRoomOnly`, ligado: senão os Hollows das salas vizinhas viriam todos; `Noise.Emit(..., sameRoomOnly)` compara o cômodo do barulho com o `currentRoom` do inimigo, cômodo desconhecido = vale o alcance).
  - **Reação** (`EnemyBrain.Alert`): ouvir ou levar tiro (dano com direção) → sabe onde o player está, renova a memória e, em Idle, Return ou Search, começa a perseguir se `CanChase` (território respeitado). Perseguindo, só renova. `Show Debug` loga cada barulho ouvido.
- **Andar estilo RE2 (feito, falta testar):** `GaitProfile.turnSlowdown` (0..1, padrão 0). Seguindo o caminho, o `EnemyMotor` não freia nem para para virar: anda reto para onde o corpo está virado e vai girando aos poucos (`turnSpeed`, `reactionTime`), enquanto a cabeça já segue o player (`EnemyLook`). Visto de costas ou virado para a parede, ele anda para a parede olhando para o player e vai virando. 1 = comportamento antigo (freia depois de `fullSpeedAngle`, para e gira depois de `stopAngle`). Travessia de porta (`StepStraight`) continua alinhando antes, para não raspar no batente.
- Depois: Parte 5 (ativação).

### Parte 7: dano localizado

| Sub-parte | Conteúdo | Status |
|---|---|---|
| 7a | `Combat/Hitbox.cs` (`enum BodyPart`: Torso, Head, LeftArm, RightArm, LeftLeg, RightLeg; `IDamageable` que repassa para `EnemyHealth.TakeHit(amount, part)`). Hitboxes são **triggers** (não empurram player/porta, visão e chão das pernas ignoram triggers), sem Rigidbody. `Editor/HollowHitboxSetup.cs`: menu **Tools > Amidst Doubts > Setup Hollow Hitboxes** cria `Hitbox_*` (cápsulas em metros, escala do osso desfeita) na cabeça, pescoço (conta como cabeça), bacia/coluna/peito, braço/antebraço/mão e coxa/canela/pé. `EnemyData`: `headMultiplier` 3, `torsoMultiplier` 1, `armMultiplier` 0.5, `legMultiplier` 0.5. `EnemyHealth`: `TakeHit`, evento `Damaged(part, damage)`, `Health`, `HasHitboxes` (dano sem parte = torso). `PlayerShooting.CastShot`: `Physics.SyncTransforms` (colliders na pose da tela), `RaycastNonAlloc` com triggers, o mais próximo que pode ser atingido: hitbox ou collider sólido; pula outros triggers e a cápsula de movimento de inimigo com hitboxes (tiro ao lado do braço passa) | feito e testado |
| 7b | `EnemyData` (Limbs): `armHealth` 20, `legHealth` 20 (dano já multiplicado; pistola = 4 tiros no membro), `crippledArmDamage` 0.6. `EnemyHealth`: vida por membro, `IsCrippled(part)`, `CrippledArms`, `LegCrippled`, `AttackScale` (0.6 por braço inútil), evento `Crippled(part)`. `EnemyBody`: braço inutilizado amolece em 0.25 s e pende reto para baixo (braço e antebraço mirados na direção de pendurar), atrasado atrás do movimento do corpo (`DeadArmTrail`, `DeadArmSmoothTime`). `Apply` agora converte usando a pose **animada** do osso (pose final do frame anterior sem o offset), mais certo com offsets grandes. `EnemyBrain`: ataque × `health.AttackScale`. Perna inutilizada só marca e loga (a queda é a 7c) | feito e testado |
| 7c | Decidido: **uma perna inutilizada já derruba**. `EnemyBrain.OnCrippled` (evento do `EnemyHealth`): `crawling` para sempre; `EnemyLegs.Release()` e `EnemyBody.Release()` (rig com peso 0, modelo de volta ao lugar, componente desligado: os clips assumem); `agent.speed` = `crawlSpeed` (0.35) × `speedScale` do indivíduo; `EnemyVision.SetEyeHeight(crawlEyeHeight 0.4)`; cápsula de movimento baixa (`crawlColliderHeight` 0.6, raio no máximo metade); alcance `crawlAttackRange` (1). Durante a queda (`IsFalling`) o `Update` do cérebro para e a travessia de link espera (`MoveStraight`). Mesmos estados (perseguir, buscar, voltar, porta) rastejando. `EnemyAnimator`: `Fall()` (cross-fade `fallFadeTime` para o estado `Fall`), `IsFalling`; rastejando, o clip toca a `speed / crawlClipSpeed` (0.4 m/s, ajustar até a mão não escorregar), mínimo `crawlIdleRate` (0.15) parado. `HollowAnimatorSetup`: importa `zombie scream.fbx` (queda) e `Hollow Crawl.fbx` (loop) como Humanoid: Copy From Other (Avatar do `Hollow Model`) se os ossos têm o mesmo nome; senão Create From This Model com mapeamento automático (Mixamo sem skin vem com `mixamorig:`, o modelo usa `mixamorig5:`, e o Copy recusa por hierarquia diferente), tudo Bake Into Pose / Original (no lugar); estados `Fall` → `Crawl` (saída em 0.85 da queda, fade 0.4 s) | feito, falta testar |
| 7d | Reação ao tiro estilo "tremidinha" (Elden Ring/RE), procedural no `EnemyBody`: cada parte tem uma **mola amortecida** (`Wobble`: tranco seco que oscila voltando, cada vez menor, sub-passos de 0.01 s) + um **tremor rápido** (Perlin, some em `hitShiverTime`). **Perna**: o **joelho chacoalha de um lado pro outro** (`EnemyLegs.SetKneeShake` move a dica de joelho do IK para o lado; quadril e pé ficam; `kneeShake` 0.15 m). **Braço**: o **cotovelo chacoalha de um lado pro outro** (o braço gira em volta da linha ombro–mão: a mão fica, o cotovelo vai e volta; `elbowShake` 35°; braço morto treme só com o tremor). Primeiro lado: o do tiro se vier de lado, senão para fora. **Cabeça**: tronco joga para trás (`headKick` 18) e `EnemyLook.Jolt` joga o olhar para trás/cima (volta sozinho). **Qualquer outro acerto (tronco)**: tronco tranca em volta da bacia, giro = (alavanca da bacia ao ponto) × (direção do tiro), tiro fora do centro torce (`torsoKick` 10) + bacia empurrada 2 cm. Força = dano / `hitReferenceDamage` (0.3× a 2×). Números no `GaitProfile` (Hit reaction: + `hitFrequency` 7 Hz, `hitDamping` 0.25, `hitShiver` 4, `hitShiverTime` 0.35), variados por indivíduo (sorteados por último). **Slow por tiro**: `EnemyData` (Hit slow and knockback) por parte: `legHitSlow` 0.5, `torsoHitSlow` 0.15, cabeça e braço 0 (fração da velocidade perdida por tiro, acumula; tiro na cabeça empurra para trás, ver ANIMATION_SYSTEM), `hitSlowMax` 0.8, `hitSlowRecovery` 0.8/s; `EnemyMotor.Slow` corta a velocidade na hora e limita a velocidade alvo até recuperar (andando e rastejando; `EnemyBrain` assina `Damaged`). Encanamento: `Hitbox.TakeShot(amount, point, direction)`, `EnemyHealth.TakeHit(..., point, direction)`, evento `Damaged(part, damage, point, direction)`. Rastejando não reage com o corpo (o `EnemyBody` está desligado), só o slow | feito, falta testar |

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
- `World/Door.cs` (`Passage`, `IBashable`, `IInteractable`): `hinge`, `openAngle`, `openSpeed`, `openAcceleration`, `closeSpeed`, `closeAcceleration`, `pushClearance`, `pushSoftness`, `pushSlowdownRecovery`, `closeDelay`, `autoClose`, `playerCanOpen`, `interactDistance`, `peekAngle`, `pushSlowdown`, `maxHealth`; abre para longe de quem abre (`OpenDirection`); `Hold(Component)`/`Release(Component)` mantêm aberta (inimigos, marca `openedByEnemy`); `UpdatePush()` mantém a folha à frente do player e chama `PlayerController.ApplyPushSlowdown(multiplier, recovery)`; `Interact()` pelo `PlayerInteractor` (que busca `IInteractable` no pai do collider): fresta (`Peek`) / abrir de vez / fechar; trigger só acha o player se ele nascer depois (o player não tem tag); `SweepBodies()` empurra player e inimigos na frente da folha (`TryGetPush`: girar junto ou sair pela ponta, o menor; `LimitBy`: para a folha se o corpo não saiu); `IsOpen` = totalmente aberta; context menu **Debug: Bash 10** (só em Play).
- `Editor/LevelObjectsMenu.cs`: porta 1.5 × 2.5 com folha de 0.2 de espessura, criada já girada 90° em Y (paredes correm ao longo do Z; vale também para Open Passage), lados a 1 m do centro (raio 0.5 do agente), corte de 0.4 de profundidade.
- `ScriptableObjects/EnemyData.cs`: `maxHealth`, `moveSpeed`, `viewDistance`, `viewAngle`, `eyeHeight` (a partir do pé), `loseInterestTime` (sem ver → Search), `searchLookTime`/`searchRooms`/`trailTime` (Parte 6a), `attackRange`/`attackDamage`/`attackCooldown`, `doorDamage`, `bashCooldown`, `bashGiveUpTime`, `capabilities` (`[Flags] EnemyCapabilities`: `OpenDoors`); `Can(cap)`.
- `AI/EnemyVision.cs`: cone + raycast; aceita acerto em filhos do alvo; gizmo.
- `AI/EnemyBrain.cs`: estados `Idle`/`Chase`/`Attack`/`Return`; `autoTraverseOffMeshLink = false`; coroutine `TraverseLink()` pega a `Door` do `link.owner`, abre (`OpenDoors`) ou bate até abrir/desistir, `Hold` durante a travessia, `CompleteOffMeshLink`, `Release`. Casa = spawn ou centro da `HomeRoom` manual (Parte 4); estados e rota detalhados na tabela da Parte 4. Usa o `CharacterController` do player como alvo (o prefab também tem um `CapsuleCollider` desativado).
- `AI/EnemyHealth.cs`, `Units/Player/PlayerHealth.cs`: `IDamageable`; ainda sem game over.
- `Editor/EnemyMenu.cs`: cápsula com `NavMeshAgent` (`baseOffset` 1) e o primeiro `EnemyData` do projeto.
- Assets: `Data/Enemies/HollowData.asset`, `Prefabs/Units/Hollow.prefab`, `Prefabs/Level/` (Walls: `Wall2`, `Wall10`, `WallDoor`; Rooms: `Room`).

- `World/Zone.cs`: só marca a zona; `color` (aleatória ao adicionar) para os gizmos.
- `World/Room.cs`: `seed` opcional (Transform); `GetSeedPoint()` = seed ou centro dos colliders não-trigger da room; `Zone` = `GetComponentInParent<Zone>()` (cacheado só em Play).
- `World/Map.cs`: no `Level`. `Map.Instance`; `GetRoomAt(pos)`; `GetConnections(room)`; `Rooms`; `Connections` (`RoomConnection`: `passage`, `roomA` = lado A, `roomB` = lado B, `IsBorder`, `GetOtherRoom`); `cellSize` (0.5); `showRooms`.
- `World/RoomMapData.cs`: ScriptableObject com `cellSize` e a lista de `RoomCell` (`x`, `z`, `y`, `room`; `room` -1 = chão sem room).
- `AI/EnemyBrain.cs` debug: `showDebug` (em Play, sem precisar selecionar) mostra estado/flags (`HELD`, `OUTSIDE`, `LINK`) e room acima da cabeça, caminho da NavMesh em ciano e destino do trecho (amarelo = lado de passagem, vermelho = destino final). Exige Gizmos ligados e o componente expandido no Inspector.
- `World/RoomTracker.cs`: checa a room a cada `checkInterval` (0.2 s; 0.05 no player dá troca mais precisa); `CurrentRoom`, `CurrentZone`, evento `RoomChanged(anterior, nova)`. O nome da room na tela foi removido (2026-12-02); o menu principal também não mostra mais o botão Select Scene (desativado na cena `MainMenu`).
- `Editor/MapBaker.cs`: `NavMeshAssetManager.StartBakingSurfaces` (assíncrono) → `BakeRooms`: `NavMesh.CalculateTriangulation`, solda vértices, vizinhança por vértice compartilhado, flood por room, grid, conexões pelos lados das passagens, validação no Console (com resumo `X rooms, Y connections (Z zone borders), E errors, W warnings`). `MapEditor` põe o botão **Bake Map** no Inspector do `Map`.

**Hollow** (único inimigo por enquanto; Crawler e Victor ficam para depois): cápsula, não patrulha, detecta por cone de visão, persegue, arromba porta e ataca.

Parte 3: grafo confirmado. A troca de room no meio da porta não foi testada à parte; ficou aceita.

### Parte 4 (4a–4c testadas, 4d falta testar)

| Sub-parte | Conteúdo | Status |
|---|---|---|
| 4a | `AI/EnemyTerritory.cs`: `TerritoryMode` (`Zone`/`Room`/`Zones`), `homeRoom` opcional (vazio = room do spawn), lista `zones`, exceções `extraRooms`/`blockedRooms`, `HomeRoom`, `HomeZone`, `Contains(Room)`/`Contains(Vector3)`, aviso de HomeRoom fora do território, gizmo ao selecionar (o `Map` pinta o território de verde e o resto de escuro numa camada só; `HOME` amarelo ou `NO HOME` vermelho no inimigo; Inspector mostra `Home Room (auto)`). Um `Map` só por cena (bake recusa e Play acusa se houver dois); bake de rooms espera a NavMesh nova carregar. `EnemyBrain` exige o componente (adiciona em runtime se faltar); casa = spawn ou centro da `homeRoom` manual; desiste também com o player a mais de `EnemyData.giveUpDistance` (30 m) | feito e testado |
| 4b | Bake Map cria a área `ZoneBorder` (`Map.ZoneBorderArea`) se faltar e a aplica no `NavMeshLink` das passagens de fronteira (volta a Walkable se deixar de ser). `EnemyTerritory.CrossesZones()`: território numa zona só → `EnemyBrain` tira `ZoneBorder` do `areaMask` (caminho para outra zona vira parcial e para na borda). Antes de cruzar qualquer link, `InTerritory(link.endPos)`; fora → não cruza, `heldAtBorder` (parado na borda, olhando o player) até o player voltar ao território ou perder o interesse. Ponto sem room conta como dentro | feito e testado |
| 4b.2 | Rota pelo grafo: `Map.FindRoute(from, to, canEnter, allowDestination)` (BFS por passagens). `EnemyBrain.TravelTo` anda room a room: vai ao lado da próxima passagem nesta room (`SideReachDistance` 0.6), depois ao lado oposto (cruza o link), recalcula na room nova. Destino numa room proibida → anda até a passagem dela e para (`heldAtBorder`); sem rota → espera parado. Regra: o território só impede de **sair**; fora dele (`insideTerritory` falso) pode entrar em qualquer room não bloqueada e o `areaMask` inclui `ZoneBorder`. Nasceu fora → `GoHome` no Start; fora do território só persegue player que está no território ou na mesma room. HomeRoom em Blocked Rooms = erro. Inspector avisa spawn fora (`walks home on start`) | feito e testado |
| 4c | `Passage`: `requiredCapabilities`, `access` (`Everyone`/`OnlyListed`/`AllExceptListed`) + lista `enemies` (`EnemyData`), `Allows(data)`, `IsRestricted` (gizmo `RESTRICTED` laranja). `Map.FindRoute(..., canUse)` filtra passagens. Perseguindo: evita passagens proibidas; sem outra rota, vai até a proibida mesmo (`walkUpToForbidden`). Na travessia de passagem proibida nunca cruza: porta fechada → `BashDoor(door, 0)` até `bashGiveUpTime`, depois volta para casa; aberta → `heldAtBorder`. Voltando para casa só usa passagens permitidas. `heldAtBorder` agora espera até o player mudar de room (`heldTargetRoom`) | feito e testado |
| 4d | `World/PassageHistory.cs` (no player, exige `RoomTracker`; o `EnemyBrain` adiciona em runtime se faltar): a cada `RoomChanged` registra `PassageCrossing` (`passage`, `fromRoom`, `toRoom`, `time`; passagem mais próxima entre as duas rooms), guarda `capacity` (16), `logCrossings`, `TryGetLastExit(inside)`. `Map.GetConnection(passage)`. Estado `Blocked` no `EnemyBrain`: player numa room onde não pode entrar → pega a última saída do território no histórico, vai ao lado de dentro dela (`BorderArriveDistance` 0.3) e, ao chegar, espera `EnemyData.borderWaitTime` (8 s) olhando o player/passagem; porta fechada → bate (dano real com permissão, 0 sem), nunca cruza. Player volta para room permitida → Chase; no alcance → Attack; tempo esgotado → casa. Sem histórico cai no `heldAtBorder` | feito, falta testar |

### Parte 6: IA mais esperta

| Sub-parte | Conteúdo | Status |
|---|---|---|
| 6a | Estado `Search` no `EnemyBrain`. `Chase` vira `Search` quando chega ao último ponto visto sem ver o player ou passa `loseInterestTime` sem ver (vale também no `heldAtBorder`, que deixa de esperar para sempre se não vê). Desistência direta para casa só por `giveUpDistance` ou `!CanChase`. Search: vai ao `lastKnownPosition`, olha em volta (seno de ±70° em `EnemyData.searchLookTime`, 3 s), depois checa `searchRooms` (2) rooms: 1º palpite = rastro (`PassageHistory`: travessia saindo da room onde foi perdido entre `lastSeenTime − 0.5` e `+ trailTime` (3 s), "ouviu sair"); rastro para room proibida → `lastKnownPosition` vira ponto dessa room e `TryStartBlocked`; sem rastro → vizinha na direção em que o player andava (`lastSeenVelocity`, peso 2 × dot + aleatório); depois vizinhas aleatórias não checadas (`CanEnter` + `CanUse`). Ponto de cada room = `RoomPoint` (seed amostrada na NavMesh). Timeout por ponto 15 s. `RefuseCrossing` no Search pula para o próximo ponto. Debug: `LOOK`, `(N left)`, esfera magenta no ponto | feito, falta testar |
| 6c.1 | Corpo lento estilo zumbi: `AI/EnemyMotor.cs` (`[DefaultExecutionOrder(50)]`, o `EnemyBrain` exige e adiciona em runtime se faltar). O agent só planeja: `updateRotation` falso, `isStopped` + `velocity` zero todo frame; o motor anda com `agent.Move(forward × speed)` (só para frente, desliza na parede, nunca sai da NavMesh) rumo ao `steeringTarget`. Giro: `turnSpeed` 90°/s, `turnAcceleration` 180°/s² (curva de frenagem), `reactionTime` 0.5 s (direção percebida segue a real com atraso exponencial). Velocidade: `acceleration` 2 m/s²; caminho até `fullSpeedAngle` (25°) = velocidade cheia, além de `stopAngle` (75°) = para e gira no lugar; desacelera nos últimos 0.4 m. API: `FacePoint`/`FaceDirection` (girar no lugar, pedido por frame), `StepStraight(target)` (travessia da passagem em linha reta com as mesmas regras), `ResetMotion` (após empurrão da porta). `EnemyBrain`: `FaceTowards`, idle, olhar do Search e `MoveStraight` passam pelo motor; ataque só acerta com o player a até `AttackAngle` (40°) da frente | feito, falta testar |
| 6c.2 | Cambaleio (ruído na direção, velocidade pulsando nos passos) + variação por Hollow (seed) | a fazer |
| 6c.3 | Root motion (o walk move o corpo) e turn no lugar (precisa de clips) | a fazer |
| 6b | Hearing: passos/tiros/portas geram ruído com raio; inimigo ouve → vai ao ponto (`Search` a partir dali) | a fazer |

### Próximas partes

| Parte | Conteúdo |
|---|---|
| **4. Território** ← em teste (4d) | Seção 6 + permissões da seção 4 + dano 0 em porta proibida + área `ZoneBorder` no link das passagens de fronteira (definida no bake) + realce do território ao selecionar um inimigo. O `EnemyBrain` troca "posição de spawn" por `HomeRoom` |
| 5. Ativação | Seção 7 (usa `Map.GetConnections` para andar no grafo) |

### Pendências

- **Bug (anotado pelo usuário em `context/notes.txt`): Hollow arromba portas meio abertas.** `Door.IsOpen` só é verdadeiro com a porta totalmente aberta, então numa porta entreaberta (fresta, empurrada até a metade) o `TraverseLink` cai no `OpenDoor`/`BashDoor`. Corrigir: sem `OpenDoors`, empurrar a folha ao passar (como o player) quando a abertura já deixa passar ou quando dá para empurrar; bater só com a porta fechada.

- **Bug: inimigo encarando o player numa sala onde não pode entrar** fica parado na passagem para sempre. No `Blocked`, ao voltar para casa ele ainda vê o player → `Chase` → `Blocked` de novo (ciclo); no `heldAtBorder` (passagem proibida aberta) não há tempo limite enquanto ele continua vendo (sem ver, desde a 6a vira `Search` após `loseInterestTime`). Proposta: tempo limite também no `heldAtBorder`, lembrar que desistiu e não voltar a perseguir enquanto o player estiver numa sala inacessível, e esperar recuado da porta (fora do arco da folha) exceto para bater.
- Largura/altura configuráveis em `Door`/`Passage` (portão, duto) + `TraversalType` com animação.
- Game over quando o player morre.
- PR `feature/enemy-ai` → `develop`.

### Em aberto

- Percepção além da visão (audição, reagir a tiro).
- Patrulha.
- Animações do Hollow.
