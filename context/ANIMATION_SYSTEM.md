# Sistema de Animação Procedural dos Inimigos

Documento de design e status da animação dos inimigos do Amidst Doubts: animações base + ajustes procedurais + variação individual por seed. Em andamento: Parte A feita (locomoção Idle/Walk); Parte B (cabeça olhando o player) em teste.

## Convenções

As mesmas do [ENEMY_SYSTEM.md](ENEMY_SYSTEM.md): nomes no código em inglês, sem namespaces, sem asmdef, `[SerializeField]` em campos privados, partes pequenas testadas no `_Sandbox` antes da próxima.

---

## 1. Objetivo

- O jeito de se mover diz **quem** o inimigo é: uma velhinha anda como velhinha, curvada, lenta, com tremor.
- **Cada indivíduo é um pouco diferente**: duas velhinhas não andam idênticas.
- Tudo sai de uma **seed**: a seed define os inimigos de uma zona (ou de várias zonas). A mesma seed gera sempre os mesmos inimigos.
- Mais tarde: definir por zona se os inimigos gerados são mais fáceis ou mais difíceis.
- Inimigo novo deve ser **um asset com números**, não uma animação nova, exceto quando o andar base for muito diferente (ex.: rastejar).

## 2. Decisões

- **Inimigos humanoides.** Rig **Humanoid** na Unity, para reaproveitar animações entre modelos (*retargeting*).
- **Ferramentas grátis primeiro**: pacote oficial **Animation Rigging** (`com.unity.animation.rigging`, ainda não instalado) + Animator/Mecanim + animações do **Mixamo** ou feitas no Blender.
- **Assets pagos só se estritamente necessário.** Candidatos, se um dia faltar algo: **Final IK** (IK do corpo inteiro, Grounder) e **PuppetMaster** (ragdoll ativo: reação física a tiro, empurrão da porta, queda). Ambos da RootMotion.
- **Modelo final ainda não existe.** Por enquanto o Hollow usa uma placeholder do Mixamo (seção 6). O pipeline do modelo final faz parte do plano.

## 3. Camadas

A animação final é a soma de camadas, da mais "fixa" para a mais "viva":

| Camada | Ferramenta | O que faz | Exemplo: velhinha |
|---|---|---|---|
| 1. Clip base | Animator (blend tree por velocidade) | O andar em si | Andar de idoso (Mixamo) |
| 2. Ritmo | Script → Animator + `NavMeshAgent` | Velocidade, tamanho do passo, velocidade do clip | Lenta, passos curtos |
| 3. Postura | Animation Rigging (Override / Multi-Rotation) | Coluna, cabeça, ombros | Coluna curvada, cabeça para frente |
| 4. Assimetria | Layer com Avatar Mask ou offset de IK | Mancar, um lado mais rígido | Manca levemente da perna direita |
| 5. Ruído | Script (Perlin noise) + Damped Transform | Tremor, balanço, respiração | Mãos tremendo, cabeça balançando |
| 6. Reações | Animation Rigging (Multi-Aim, Two Bone IK) | Olhar para o player, pés no chão, mãos alcançando | Cabeça vira devagar para o player |

Cada constraint do Animation Rigging tem peso de 0 a 1, controlado por script. É por esses pesos e pelos parâmetros do Animator que a variação entra.

## 4. Dados: arquétipo → traços individuais

- **`LocomotionProfile`** (ScriptableObject, um por arquétipo: velhinha, homem adulto, criança…): não guarda valores fixos, guarda **faixas**. Ex.: curvatura da coluna 25°–40°, velocidade 0.6–0.9 m/s, chance de mancar 30%, tremor 0.2–0.6. Também define os clips base.
- **`LocomotionTraits`** (dados de um indivíduo): os valores sorteados dentro das faixas do profile. Gerados uma vez, no spawn.
- **Seed**: seed da zona + índice do spawn → seed do indivíduo → `System.Random` próprio (nunca o `UnityEngine.Random` global, que faria a ordem de execução mudar o resultado).
- Gameplay e visual andam juntos: traços que mudam o movimento (ex.: velocidade) também precisam valer para o `NavMeshAgent`, senão o pé escorrega. Provavelmente como multiplicadores sobre o `EnemyData` (a decidir).
- Dificuldade por zona (mais tarde): a zona desloca as faixas ou escolhe arquétipos mais/menos perigosos.

## 5. Sincronizar animação e NavMesh

- Hoje o `NavMeshAgent` move o inimigo. A animação acompanha: o parâmetro de velocidade do Animator vem de `agent.velocity`, e a velocidade do clip é ajustada (velocidade do agente ÷ velocidade natural do clip) para o pé não escorregar.
- Alternativa: *root motion* (a animação move o personagem e o agente só guia). Mais fiel, mais trabalho. Decidir na Parte A.
- Pés no chão em escada/rampa: IK de pé do Humanoid (`OnAnimatorIK`) ou Two Bone IK do Animation Rigging com raycast.

## 6. Pipeline de modelo

Caminho:

1. **Para testar o sistema**: personagem humanoide do Mixamo como placeholder (**feito**, ver Status).
   - Mixamo baixa **uma animação por arquivo**. Personagem uma vez (FBX for Unity, T-pose); cada animação separada com **Skin: Without Skin**, 30 FPS, Keyframe Reduction: none, e **In Place** nas de andar (quem move é o `NavMeshAgent`).
   - Na Unity: personagem com Rig **Humanoid** + **Create From This Model**; animações com Rig **Humanoid** + **Copy From Other Avatar** (Avatar do personagem), **Loop Time** e **Loop Pose** ligados.
2. **Modelo final**: modelado no Blender → rig pelo **auto-rigger do Mixamo** ou pelo **Rigify** do Blender → export FBX (mesmo cuidado de export do [WEAPON_SYSTEM.md](WEAPON_SYSTEM.md)) → na Unity, Rig = **Humanoid** e conferir o Avatar.
3. Como é Humanoid, as animações e o sistema da placeholder continuam valendo quando o modelo final entrar.

## 7. Partes (proposta)

| Parte | Conteúdo |
|---|---|
| A. Humanoide andando | Placeholder humanoide no prefab do Hollow (a cápsula fica só como collider), Animator com Idle/Walk em blend tree, velocidade sincronizada com o `NavMeshAgent` sem escorregar |
| B. Rig procedural | Instalar Animation Rigging, `RigBuilder` no inimigo, cabeça olhando o player (Multi-Aim), constraints de postura com peso por script |
| C. Profile e seed | `LocomotionProfile` com faixas, `LocomotionTraits` sorteado por seed, script aplicando ritmo, postura, assimetria e ruído. Testar: várias velhinhas lado a lado, todas diferentes |
| D. Pés no chão | IK de pé em escada/rampa |
| E. Ações | Ataque, bater na porta, reação a tiro e ao empurrão da porta, morte |
| F. Geração por zona | Seed por zona, quais arquétipos aparecem, dificuldade por zona |

## 8. Andar procedural (Hollow)

Decidido depois da Parte A: o Hollow para de usar o clip de walk. **O script decide onde cada pé pisa e o IK dobra a perna** até lá. O Idle fica só como pose base (sem ele o corpo cai em T-pose).

- **Pé de apoio** fica travado na posição do mundo onde pisou → não escorrega em nenhuma velocidade (some o `walkClipSpeed`).
- **Pé no ar**: quando o corpo se afasta demais, o pé levanta e vai em arco até o ponto previsto (posição do corpo + velocidade × tempo do passo), achado por raycast no chão → escada e rampa de graça (cobre a Parte D).
- **Ciclo** de 0 a 1: esquerdo pisa numa metade, direito na outra; cadência = velocidade ÷ tamanho do passo.
- **Corpo reage aos pés**: bacia sobe/desce e balança para o pé de apoio; coluna e ombros giram ao contrário; braços balançam opostos às pernas, com atraso; ruído.
- **Combina com o `EnemyMotor`**: o motor move o corpo e os pés acompanham (inclusive passinhos ao girar no lugar).
- **Ferramenta**: Animation Rigging, como a cabeça da Parte B. O script move alvos no `Update` e as constraints aplicam (Two Bone IK nas pernas, rotações com offset no resto). Nada de girar osso no `LateUpdate`, que quebraria a mira da cabeça.
- **Variação por números** (liga com a Parte C): tamanho e altura do passo, cadência, abertura das pernas, mancar (passo curto e mais tempo no chão de um lado), arrastar o pé, tropeço na curva.
- **Risco**: andar procedural básico parece robô/inseto. O que dá cara de gente é a bacia, a coluna e os braços → muito ajuste de número, por isso em partes.

| Parte | Conteúdo | Teste |
|---|---|---|
| P1. Pernas com IK | Two Bone IK nas duas pernas (alvo do pé + dica do joelho), menu de setup como o do rig; parado, os pés grudam no chão por raycast | Hollow parado em rampa e escada, pés no chão |
| P2. Passos | Ciclo, pé de apoio travado, arco do pé no ar, cadência pela velocidade; walk sai do Animator | Perseguir, voltar para casa, girar no lugar, sem escorregar |
| P3. Corpo | Bacia (sobe/desce, balanço), coluna contra-rotação, braços | Parecer andar, não robô |
| P4. Zumbi | Arrastar pé, mancar, ritmo irregular, tropeço; parâmetros num `GaitProfile` | Hollow com cara de Hollow |
| P5. Seed | Parâmetros sorteados por indivíduo (Parte C) | Vários Hollows lado a lado, todos diferentes |

---

## Status

### Onde paramos

- **Trabalho ativo: andar procedural (seção 8). P1, P2 testadas; P3 e P4 rodando (asset `HollowGait` criado e no prefab, usuário ajustando números: passos maiores/mais lentos via `stepDistance`/`stepLead` e `moveSpeed` do `HollowData`). P5 com código feito e compilando, falta testar.** Tudo commitado. Próximo: testar a P5 e continuar o ajuste fino do `HollowGait` (usuário descreve o que vê, eu digo os campos; **não rodar o preset de novo**, apaga os ajustes). Depois: cabeça pendendo (opcional, `EnemyLook`), trocar o Idle por uma pose curvada estática (opcional), Parte E (ações: braços esticando para o player, ataque), Parte F (seed da zona).
  - `Editor/HollowLegSetup.cs`: menu **Tools > Amidst Doubts > Setup Hollow Legs** cria `LegRig` no `Hollow Model` (primeiro layer do `RigBuilder`, antes do `LookRig`) com `LeftLegIK`/`RightLegIK` (Two Bone IK, rotação com Maintain Offset), `LeftFootTarget`/`RightFootTarget` e `LeftKneeHint`/`RightKneeHint` (0.5 m à frente do joelho), mede os tornozelos no bind pose (`leftRest`/`rightRest`) e adiciona o `EnemyLegs`. Rodar de novo substitui o `LegRig`.
  - `AI/EnemyLegs.cs` (root, `DefaultExecutionOrder(100)`, depois do motor):
    - **Chão (P1)**: o lugar de cada pé = posição de repouso no frame do corpo (`stanceWidth`/`stanceForward` ajustam a base), raycast no chão (`stepUp`/`stepDown`, ignora o próprio inimigo e outros inimigos), pé inclina com a rampa; pé mais baixo que o chão do corpo → modelo desce (`maxHipDrop`, `hipSmoothing`).
    - **Passos (P2)**: pé de apoio travado no mundo; mede a própria velocidade pela posição (salto > 1 m = teleporte → pés vão direto pro lugar). Pé pisa quando o corpo se afastou `stepDistance` (0.3) do ponto de pouso, ou girou `stepAngle` (35°) → passinhos ao girar no lugar. Um pé no ar por vez (o mais atrasado primeiro). Duração `stepDuration` (0.35 s, menor andando rápido), arco `stepHeight` (0.12), pousa à frente `stepLead` (0.25 s de velocidade) e o ponto de pouso acompanha o corpo durante o passo. Parado por `settleDelay`, pé fora mais de `settleDistance` ajeita. Pé a mais de `maxReach` do corpo → snap. `showDebug`: raios do chão e esferas nos pés (ciano apoiado, amarelo no ar).
  - `AI/EnemyAnimator.cs`: `useWalkClip` (desligado) — desligado, o Animator fica no Idle (pose base) e as pernas são do `EnemyLegs`; ligado, volta o walk da Parte A (para comparar; com o IK das pernas ligado os pés continuam do `EnemyLegs`). `Speed` exposto.
  - Teste: parado no plano (pés sem tremer), rampa, degrau; perseguição e volta para casa (passos alternados, pé sem escorregar, sem pé cruzando o outro); girar no lugar (passinhos); parar (pés ajeitam); travessia de porta; empurrão da porta (snap). Ajustes prováveis: `stepDistance`/`stepLead` (tamanho do passo), `stepDuration`, `stepHeight`, `stanceWidth`. Pé girado torto = offset de rotação capturado no bind (o `RigBuilder` monta no `OnEnable`, com o pé na pose do prefab).
  - **P3 (corpo):**
    - `Editor/HollowBodySetup.cs`: menu **Tools > Amidst Doubts > Setup Hollow Body** (precisa do Setup Hollow Legs antes) cria `BodyRig` no `Hollow Model` como **primeiro** layer do `RigBuilder` (ordem: `BodyRig` → `LegRig` → `LookRig`: o IK conserta as pernas na bacia mexida e a cabeça mira por cima do tronco) com um **Override Transform em Pivot space, sem source** em Hips (posição e rotação), Spine, Chest, braços e antebraços. Pivot sem source = o `position`/`rotation` do constraint é **somado** à pose animada no espaço do osso (conferido no `OverrideTransformJob`; os campos são `SyncSceneToStream`, então mudar por script vale no frame). O Setup Hollow Legs agora insere o `LegRig` logo depois do `BodyRig`.
    - `AI/EnemyBody.cs` (root, `DefaultExecutionOrder(110)`, depois do `EnemyLegs`): lê `EnemyLegs.Velocity` e `IsSwinging(left, out progress)`. Bacia: desce `bobHeight` com os dois pés no chão e sobe no meio do passo, desloca `swayWidth` para o pé de apoio (`swaySmoothTime`), gira `hipTwist` com a perna que vai à frente, cai `hipDrop` do lado da perna no ar. Coluna (metade em Spine, metade em Chest): gira contra a bacia (`counterTwist`), inclina com a velocidade (`leanPerSpeed`) e a aceleração (`leanPerAcceleration`, `maxAccelerationLean`, `leanSmoothTime`). Braços: balançam `armSwing` contra a perna do mesmo lado com atraso (`armSmoothTime`), antebraço dobra `elbowBend` no balanço para frente. Tudo escala com `speed / fullMotionSpeed`. Converte rotação/deslocamento do mundo para o espaço do osso usando a pose do frame anterior.
    - `EnemyLegs`: rolamento do pé — no começo do passo o calcanhar sobe (`toeOffAngle`, tornozelo sobe em volta da ponta do pé, `footLength`), no fim a ponta sobe para o calcanhar bater (`heelStrikeAngle`) e o pé assenta em `landTime`. Passinhos (girar/ajeitar) quase não rolam (escala com a velocidade até 0.5 m/s).
    - Teste: rodar Setup Hollow Body; andar e olhar de lado e de frente. Sinais (se algo for pro lado errado, é sinal trocado no `EnemyBody`): braço esquerdo vai à frente com a perna direita; bacia vai para o lado do pé no chão; tronco inclina para frente ao arrancar; ombros giram contra a bacia; pé sai pela ponta e entra pelo calcanhar. Cabeça continua mirando o player. Parado: tudo volta ao Idle.
  - **P4 (jeito Hollow):**
    - `ScriptableObjects/GaitProfile.cs` (menu **Create > Amidst Doubts > Gait Profile**, campos públicos como o `EnemyData`): **todos os números do andar** saíram do `EnemyLegs`/`EnemyBody` e foram para cá (base, passos, rolamento, bacia, coluna, braços) + traços: `leftArmSwing`/`rightArmSwing` (braço morto), postura (`hunch`, `crouch` = quadril sempre mais baixo e joelho dobrado pelo IK, `armHang`, `armSpread`), arrastar (`dragSide`, `dragAmount`: pé quase não levanta, passo mais lento, quase não rola, ponta do pé para baixo raspando), mancar (`limpSide`, `limpAmount`, `limpDip`: perna ruim balança devagar, a boa corre para pegar o peso e pisa antes, corpo afunda e a bacia cai mais em cima da perna ruim), `irregularity` (por passo: duração ±25%, altura ±40%, distância do próximo passo ±25%, posição ±3/4 cm, giro ±8°), tropeço (`stumbleChance` por passo, ×3 girando acima de `stumbleTurnRate`; passo rápido e longo, tronco cai para frente `stumbleLean` e braços vão à frente, some em 0.6 s), tremor (`tremor`, `tremorSpeed`: Perlin na coluna e nos braços). `enum GaitSide` (None/Left/Right), `IsSide`. Padrão = andar humano neutro; context menu **Apply Hollow Preset** (botão direito no título do componente do asset) preenche o zumbi "cambaleante" (referência de estilo: zumbis lentos de survival horror): passos curtos, lentos e arrastados, pé chato, joelho dobrado (`crouch` 0.06), base larga; corpo inteiro balança de um lado pro outro com os passos (sway 0.09, hipDrop 9°, ombros acompanhando a bacia com `counterTwist` 0.3); curvado 22°, braços pesados caídos para frente e para fora, o direito quase parado; pé direito arrasta um pouco e a perna direita manca; ritmo bem irregular (0.75), tropeça com frequência (12%, mais girando), tremor lento. Rodar o preset de novo sobrescreve os valores do asset.
    - `EnemyLegs`: `profile` (vazio = padrão humano) e `seed` (ver P5) → `System.Random` próprio. Expõe `Gait`, `Stumble`, `NoiseOffset`. Ficaram no componente só rig, chão, `footLength`, `maxReach`.
    - `EnemyBody`: lê tudo de `legs.Gait`; sem campos próprios além do rig.
    - Os valores antigos dos campos no prefab eram todos o padrão (nada de ajuste perdido).
    - Teste: criar `Data/Enemies/HollowGait` (Create > Amidst Doubts > Gait Profile), **Apply Hollow Preset**, arrastar para `Profile` no `EnemyLegs` do prefab `Hollow`. Comparar com o campo vazio (humano). Ver de lado: pé direito arrastando e a perna direita mancando; braço direito quase parado; curvado; tropeço de vez em quando (subir `stumbleChance` para ver); tremor.
  - **P5 (cada indivíduo diferente):**
    - `GaitProfile`: `speedScale` (multiplica o `moveSpeed` do `EnemyData`; o `EnemyBrain.Awake` aplica no agente) e bloco de variação: `variation` (cada número ± essa fração, padrão 0.15; preset Hollow 0.2), `speedVariation` (0.1; preset 0.15), `mirrorChance` (0.5: drag/manca/braço morto do outro lado), `dragChance` (0.6) e `limpChance` (0.5: chance de ter o traço). `CreateIndividual(System.Random)` devolve uma cópia (`Instantiate`) com os números do indivíduo; `Describe()` resume em texto. Campos novos têm padrão com variação, então assets antigos não precisam rodar o preset de novo.
    - `EnemyLegs`: `seed` 0 = seed da **posição de spawn** (hash ao centímetro: mesma cena → mesmos Hollows); `newIndividualEachRun` sorteia outro a cada Play (para ver várias variações). Um `System.Random` monta o indivíduo, outro (derivado da mesma seed) varia os passos. `Gait` é montado no primeiro acesso (o `EnemyBrain.Awake` roda antes do `EnemyLegs.Awake`). A cópia é destruída no `OnDestroy`. Com `showDebug`, loga o indivíduo (`Describe`).
    - Parte F: trocar a seed da posição por seed da zona + índice do spawn (precisa de spawner; Instantiate roda o Awake na hora, então o spawner terá que passar a seed antes, por exemplo instanciando desativado).
    - Teste: duplicar o Hollow algumas vezes lado a lado, `Show Debug` ligado para ver no Console o que cada um sorteou; andar, conferir que todos são diferentes (velocidade, curvatura, quem arrasta/manca e de que lado); Play de novo → os mesmos; mover um Hollow alguns centímetros → outro indivíduo.
- **Trabalho ativo: Parte E (ataque estilo RE2 remake)**. Design combinado:
  - Jogabilidade em 4 fases no `EnemyBrain`: **preparação** (0.4–0.6 s, para, levanta os braços, ainda gira devagar: é o aviso), **investida** (0.3–0.4 s, **direção travada** no fim da preparação, avança ~1–1.5 m reto sem girar), **janela de acerto** (poucos frames; acerta só se o player está **naquela hora** num cone estreito ~±30° à frente e ao alcance das mãos), **recuperação** (0.8–1.2 s, vulnerável, sem girar; mais longa se errou). Desviar para o lado funciona por regra, não por sorte da animação.
  - Animação: clip `zombie attack` de corpo inteiro com **root motion** (`OnAnimatorMove` → `agent.Move`); rigs procedurais (BodyRig/LegRig) vão a 0 em ~0.15 s durante o ataque e voltam depois (o `EnemyLegs` reposiciona os pés). Fases marcadas pelo tempo normalizado do clip. Variação: velocidade do clip por indivíduo, sorteio entre clips. Antes: conferir se o `zombie attack` anda para frente (sem In Place); se for no lugar, o avanço vira curva no código.
  - **E1 (testada)**: `EnemyBrain` estado `Attack` com `AttackPhase` (`Windup`, `Lunge`, `Recover`). Entra no `Chase` (e no `Blocked`) com o player visto a até `attackRange` e o cooldown livre; no alcance esperando o cooldown fica parado encarando. Só começa com o corpo virado para o player até `attackStartAngle` (20°); antes disso para e gira (corrige: antes dava o bote assim que via, mesmo de lado). **Windup** (`attackWindupTime` 0.8 s): parado, gira para o player no ritmo do motor (o aviso). **Lunge** (`attackLungeTime` 0.9 s, mais lenta e cadenciada a pedido): direção trava em `transform.forward` no fim do windup; avança `attackLungeDistance` 0.8 m (`crawlLungeDistance` 0.3 rastejando) por `agent.Move` em SmoothStep (acelera do zero e freia; a 1ª versão começava na velocidade máxima e o usuário achou exagerada; na E2 o root motion do clip substitui a curva); para a `LungeStopGap` 0.6 m do player se ele estiver na linha (não atravessa). Acerta uma vez se, entre `attackHitStart` 0.5 e `attackHitEnd` 1 da investida, o player está a até `attackReach` 1 m (`crawlAttackRange` rastejando) e dentro de `attackHitAngle` 30° da direção travada; dano × `AttackScale`. **Recover**: parado `attackRecoverTime` 0.8 s (acertou) ou `attackMissRecoverTime` 1.4 s (errou), depois `Chase` com `attackCooldown`. Mantém o ataque mesmo sem ver o player (comprometido). Cancelado por queda (perna) e empurrão de porta. `IsFacing`/`AttackAngle` antigos removidos. Debug (`Show Debug`): fase no rótulo (`Windup`/`Lunge`/`Recover`, `HIT`, `CRAWL`) e cone no chão (amarelo windup, laranja investida, vermelho na janela de acerto, cinza recuperação). Teste: ficar parado → acerta; dar um passo para o lado durante o amarelo → erra e ele fica parado mais tempo; recuar durante a investida → erra se sair do alcance; dano chega no `PlayerHealth`; repetir rastejando.
  - **E2 (testada)**: decidido **só da cintura para cima** (o usuário quer manter o andar procedural). `HollowAnimatorSetup` importa `zombie attack.fbx` (Humanoid, sem loop), cria `Hollow Upper Body.mask` (Avatar Mask: Body, Head, braços, dedos, IK das mãos; sem Root e sem pernas) e a camada `UpperBody` (Override, peso padrão 0) com `Empty` (padrão) e `Attack` (velocidade pelo parâmetro `AttackSpeed`). `EnemyAnimator`: com `EnemyBrain.IsAttacking` (estado `Attack`, de pé) toca `Attack` do começo e sobe o peso da camada em `attackFadeTime` (0.15 s); acabou o ataque → peso volta a 0. `attackClipSpeed` (1) para casar o golpe das mãos com a janela de acerto. Rastejando não toca (o crawl é corpo inteiro). `AttackWeight` exposto. `EnemyBody`: balanço dos braços, abertura, torção/inclinação da coluna × (1 − `AttackWeight`); a postura curvada (`hunch`) fica (apagar ela fazia o corpo endireitar e parecer inclinar para trás); tremor, braço morto e reação ao tiro continuam por cima. O deslocamento da investida continua da curva da E1 (a máscara corta bacia/pernas, de onde viria o root motion); as pernas procedurais acompanham. Se a bacia pular estranho no ataque: tirar **Body** da máscara (perde a inclinação do tronco do clip). Se ficar ruim da cintura para cima: plano B = clip de corpo inteiro só durante a investida.
  - **E3 (testada)**: `GaitProfile` (bloco Attack rhythm and voice, sorteado por último): `attackTempo` (1; divide preparação e investida, acelera o clip), `attackIrregularity` (0.15: cada ataque varia ±15%, ritmo não decorável), `voicePitch` (1). `EnemyBrain.StartAttack`: `attackTimeScale` = (1 ± irregularidade, do `EnemyLegs.RandomSpread()` = random do indivíduo) / tempo; `windupTime`/`lungeTime` = `EnemyData` × escala; exposto `AttackTimeScale`. `EnemyAnimator`: velocidade do clip = `attackClipSpeed` / escala (o golpe continua caindo na janela de acerto). **Rosnado**: `EnemyData` (Sounds) `attackGrowls` (lista de AudioClip; vazia = silêncio, o projeto ainda não tem sons), `growlVolume`, `growlDistance` (15 m); no começo da preparação toca um sorteado, 3D (AudioSource criado em runtime se faltar, rolloff linear), pitch = `voicePitch` ± 5%. Sorteio entre vários clips de ataque: fica para quando houver mais de um clip.
  - **E4 (feita, falta testar)**: agarrada estilo RE2. De pé, a investida que acerta **agarra** e toca o `zombie neck bite` (`EnemyData` Attack: grab: `grabOnHit` true, `grabBiteDelay` 1.2 s = quando os dentes pegam (dano `grabBiteDamage` 35, ignora braço inútil), `grabMaxTime` 5 s (teto se não houver animação), `grabHoldDistance` 0.7 m, `grabReleasePush` 0.8 m). **Fuga: um único aperto de Interact (E)** a qualquer momento solta (pedido do usuário: nada de ficar apertando, sem texto na tela); antes da mordida = sai ileso, e o inimigo fica na recuperação longa de erro. Sem apertar, a agarrada dura **até o fim da animação de mordida** (`EnemyAnimator.BiteFinished`: estado `Bite` da camada `UpperBody` com tempo normalizado ≥ 1), depois solta com empurrão e recuperação normal. `AttackPhase.Grab` no `EnemyBrain` (`grabBit` marca o dano já dado). `ReleaseGrab` no `StartChase` (queda, empurrão de porta) e no `OnDisable` → player nunca fica preso. Rastejando não agarra. Só um inimigo agarra por vez: com o player já preso, o `TryGrab` de outro falha e ele dá o dano normal. `IsGrabbing` exposto. **Player**: `Units/Player/PlayerGrab.cs` (o `EnemyBrain` adiciona em runtime se faltar): `TryGrab(by, transform, face, distance)`/`Release(by, shove)`, `IsGrabbed`, `BrokeFree`; trava andar (`PlayerController.MovementLocked`, gravidade continua), puxa o corpo para a frente do inimigo, `PlayerCamera.SetLookOverride(cabeça do inimigo)` (vira o player para o zumbi a `forcedTurnSpeed` 360°/s, mouse ignorado, devolve sem estalo); empurrão de 0.2 s ao soltar; solta sozinho se o inimigo for destruído/desligado. `PlayerShooting` não atira e `PlayerInteractor` não interage enquanto agarrado. `PlayerCamera` agora também começa da rotação da cena (antes começava em 0). **Animação**: `HollowAnimatorSetup` importa `zombie neck bite.fbx` e cria o estado `Bite` na camada `UpperBody`; `EnemyAnimator` faz cross-fade para `Bite` (`biteFadeTime` 0.2) ao agarrar, velocidade `biteClipSpeed` (ajustar junto com `grabBiteDelay` para o dano cair quando os dentes pegam no clip).
  - Partes: **E1** estado de ataque com as fases e acerto por janela/cone, sem animação (gizmos, testar o desvio); **E2** clip + root motion + troca procedural↔clip; **E3** ajuste fino e variação; **E4** (opcional) agarrada e mordida (`zombie neck bite`).
- O andar procedural substitui o Walk da Parte A; a Parte B (cabeça) continua valendo.
- Placeholder no projeto:
  - `Models/Characters/Hollow Model.fbx`: personagem do Mixamo, Rig Humanoid, Avatar criado dele. Pés em Y 0, topo da cabeça a ~1.76 m.
    - **Não está no repo** (105 MB por causa das texturas embutidas; o GitHub recusa arquivo acima de 100 MB). Está no `.gitignore` (FBX + `.meta`) e é copiado à mão entre as máquinas.
    - O `.meta` precisa ter **`guid: a185bfca645fbe1a09204be32c36371b`**, que é o GUID que o prefab `Hollow` e as animações (Copy From Other Avatar) referenciam. Máquina nova: colocar a FBX em `Models/Characters/` e criar/ajustar o `.meta` com esse GUID antes de abrir a Unity.
    - Pendência: versão leve no Blender (desempacotar as texturas, reduzir para 1024, exportar sem Embed Textures, sem Add Leaf Bones, mantendo o nome) para poder versionar.
  - `Animations/Enemies/Hollow/Hollow Idle.fbx` e `Hollow Walk.fbx`: só animação (clip `mixamo.com`), Humanoid com Copy From Other Avatar (`Hollow Model`), Loop Time + Loop Pose. Walk In Place.
  - `Prefabs/Units/Hollow.prefab`: `Hollow Model` como filho do `Hollow`; mesh da cápsula desligado (fica o collider); `Nose` removido. Tamanho sugerido para casar com o modelo: Capsule Collider e NavMeshAgent com altura 1.8, `baseOffset` 0.9, modelo em Y -0.9; raio 0.35 (agente Humanoid 0.45 + rebake), conferir se foi aplicado.
- **Parte A (feita e testada):**
  - `AI/EnemyAnimator.cs` (no root do inimigo): mede a velocidade real pela posição (funciona com o agente e na travessia de porta feita à mão; salto maior que 1 m num frame = teleporte, ignorado), suaviza (`speedSmoothing`), seta `Speed` no Animator. Blend Idle→Walk até `walkBlendSpeed` (0.3 m/s); depois o Walk toca a `speed / walkClipSpeed` (`walkClipSpeed` 1.2, ajustar até o pé não escorregar). Root motion desligado.
  - `Editor/HollowAnimatorSetup.cs`: menu **Tools > Amidst Doubts > Setup Hollow Animator** refaz o `AC_Hollow` (parâmetro `Speed`, estado `Locomotion` = blend tree 1D: Idle 0, Walk em `walkBlendSpeed`), liga o controller no Animator do `Hollow Model` e adiciona o `EnemyAnimator` no prefab. Rodar de novo ao trocar os clips ou o `walkBlendSpeed`.
  - Obs.: `animator.speed` vale para o Animator todo; quando entrarem ataque/batida (Parte E), mover para um multiplicador só do estado de locomoção.
- Teste: rodar o menu; Hollow parado em idle; perseguição/volta para casa sem escorregar (ajustar `walkClipSpeed` no `EnemyAnimator` do prefab); travessia de porta animando; empurrão da porta (teleporte) sem pico de velocidade.
- **Parte B (código feito, falta testar), primeira fatia: cabeça olhando o player.**
  - Pacote `com.unity.animation.rigging` 1.4.1 instalado.
  - `Editor/HollowRigSetup.cs`: menu **Tools > Amidst Doubts > Setup Hollow Rig** coloca `RigBuilder` no `Hollow Model`, cria o filho `LookRig` (`Rig`, peso 0) com `LookTarget`, `NeckAim` (Multi-Aim no Neck, peso 0.35, limite ±40°) e `HeadAim` (Multi-Aim no Head, peso 0.9, limite ±60°), ambos com Maintain Offset (funciona qualquer que seja o eixo do osso), e adiciona o `EnemyLook` no root. Ossos pelo Avatar Humanoid, com fallback pelo nome (`:Head`, `:Neck`). Rodar de novo substitui o `LookRig`.
  - `AI/EnemyLook.cs`: quando `EnemyBrain.SeesPlayer` e o player está a até `maxAngle` (80°) da frente do corpo, o `LookTarget` segue os olhos do player (câmera principal) com `followSpeed` e o peso do rig sobe em `blendTime` (0.4 s); senão o alvo volta para frente do rosto e o peso desce.
  - `EnemyBrain.SeesPlayer`: resultado da visão do frame (evita outro raycast).
  - Postura (coluna curvada etc.) ficou para a Parte C: Override Transform substitui a animação em vez de somar, e girar osso no `LateUpdate` estraga a mira da cabeça; decidir lá (provável: Multi-Rotation com offset, ou camada de animação aditiva).
- **Movimento do corpo agora é do `EnemyMotor`** (ENEMY_SYSTEM.md, Parte 6c): giro lento com atraso, só anda para frente. Combina com a Parte B (a cabeça acompanha o player antes do corpo virar). A variação por seed (6c.2) e o root motion (6c.3) estão sendo feitos lá e cobrem parte da Parte C daqui; o `LocomotionProfile` da Parte C deve alimentar o `EnemyMotor`.
- Depois: testar a Parte B (junto com o motor), Parte C (profile e seed).

### Em aberto

- Agente move + animação acompanha **ou** root motion: decidido. O `EnemyMotor` move via `agent.Move`; root motion entra na 6c.3 (o walk dita a distância, o motor só a direção).
- Mancar por layer de animação ou por offset de IK.
- Traços como multiplicadores do `EnemyData` ou valores próprios.
- Modelo final do Hollow (visual, proporções) e dos outros arquétipos.
- Morte: animação ou ragdoll (ragdoll ativo = PuppetMaster, pago).
