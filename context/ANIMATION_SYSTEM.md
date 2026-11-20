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

---

## Status

### Onde paramos

- Placeholder no projeto:
  - `Models/Characters/Hollow Model.fbx`: personagem do Mixamo, Rig Humanoid, Avatar criado dele. Pés em Y 0, topo da cabeça a ~1.76 m.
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
