# Sistema de Animação Procedural dos Inimigos

Documento de design e status da animação dos inimigos do Amidst Doubts: animações base + ajustes procedurais + variação individual por seed. Em andamento: assets da placeholder importados, Parte A a começar.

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

- Placeholder importada e commitada:
  - `Models/Characters/Placeholder/Hollow.fbx`: personagem do Mixamo, Rig Humanoid, Avatar criado dele.
  - `Animations/Enemies/Hollow_Idle.fbx` e `Hollow_Walk.fbx`: só animação (clip `mixamo.com` em cada), Humanoid com Copy From Other Avatar, Loop Time + Loop Pose. O walk foi baixado In Place.
- Nada de código de animação ainda. Animation Rigging ainda não instalado.
- **Próximo passo: Parte A.**
  1. Colocar o `Hollow.fbx` como filho do prefab `Prefabs/Units/Hollow.prefab`; esconder/remover o mesh da cápsula, mantendo o collider e o `NavMeshAgent` (conferir altura/raio contra o modelo).
  2. Criar um Animator Controller (ex.: `AC_Hollow`) com blend tree 1D por `Speed`: Idle (0) → Walk (velocidade natural do clip).
  3. Script pequeno (ex.: `EnemyAnimator`) lendo `agent.velocity.magnitude`, setando `Speed` e ajustando a velocidade do clip (velocidade do agente ÷ velocidade natural do walk) para o pé não escorregar. Root motion desligado (decisão padrão: agente move, animação acompanha).
  4. Testar no `_Sandbox`: Hollow parado em idle, andando sem escorregar na perseguição e na volta para casa.

### Em aberto

- Agente move + animação acompanha **ou** root motion (começando pelo agente; rever se o andar ficar artificial).
- Mancar por layer de animação ou por offset de IK.
- Traços como multiplicadores do `EnemyData` ou valores próprios.
- Modelo final do Hollow (visual, proporções) e dos outros arquétipos.
- Morte: animação ou ragdoll (ragdoll ativo = PuppetMaster, pago).
