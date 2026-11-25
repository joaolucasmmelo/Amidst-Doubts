# Sistema de Arma, Viewmodel e Reload

Documento de design e status da arma em primeira pessoa (braços + pistola), do pipeline Blender → Unity e do sistema de recarga. Branch: `feature/enemy-ai` (alterações ainda não commitadas).

---

## 1. Pipeline Blender → Unity

### Arquivos fonte

Pasta: `~/Blender/Course_Files_Blender_FPS_Rigging_&_Animation_Tutorial/Section_04 (Part 15-21)/Lecture_4.7 (Part 21)/`

- `4.7_Creating_the_Reload_Animation.blend` — cena principal com `Arms_Rig` (action `FP_reload`) e `Gun_Rig` (actions `GUN_reload`, `GUN_idle_pose`, `GUN_ref_pose`).
- `Gun.blend` — arma isolada. Era um Library Override linkado do arquivo 4.7, e o exporter FBX ignorava a mesh linkada. Foi feito **Make Local > All**, então a arma agora é local nesse arquivo.

Exports vão para `.../Course_Files_Blender_FPS_Rigging_&_Animation_Tutorial/exported/` e são copiados para `Assets/_Project/FPS_Animations/` (`SK_FP_Arms.fbx`, `SK_Gun.fbx`).

### Configuração de export FBX

| Opção | Valor |
|---|---|
| Limit to | **Visible Objects** (não Selected — a seleção costuma deixar a mesh de fora) |
| Object Types | Armature + Mesh |
| Apply Scalings | **FBX All** |
| Forward / Up | -Z Forward / Y Up |
| Add Leaf Bones | desligado |
| Bake Animation > NLA Strips | desligado |
| Bake Animation > All Actions | desligado (exporta só a action ativa) |

Conferir se o FBX tem mesh: no terminal, `grep -c -a Vertices SK_Gun.fbx` deve retornar 1 ou mais.

### Avisos conhecidos

- `clip ... GUN_ref_pose ... has length of 0 frames` — pose estática de um frame. Inofensivo; some com All Actions desligado ou removendo o clip na aba Animation do FBX.

---

## 2. Como a arma fica presa na mão

No Blender, **as mãos seguem a arma**, não o contrário:

- `Hand_Ctrl_R` → constraint Child Of no bone `gun_root` do `Gun_Rig`.
- `Hand_Ctrl_L` → constraint Child Of no bone `mag` (mão esquerda acompanha o pente).

Os dois rigs são exportados relativos à origem do mundo, e o offset da arma (`Gun_Rig` em Y = -0.457) já vem dentro do FBX. Por isso, na Unity:

- `SK_Gun` é filho de `SK_FP_Arms` com **Transform zerado** (posição 0, rotação 0, escala 1).
- **Não** parentear a arma no bone da mão.
- Para reposicionar o viewmodel na tela, mover `SK_FP_Arms` ou `ViewmodelHolder`, nunca o `SK_Gun` sozinho.

Hierarquia no `Player.prefab` (controllers `AC_Arms` / `AC_Gun`):

```
Player
└── CameraHolder
    └── ViewmodelHolder
        └── SK_FP_Arms      (Animator: AC_Arms)
            ├── arms
            ├── Arms_Rig
            └── SK_Gun      (Animator: AC_Gun, Transform zerado)
```

---

## 3. Reload (`PlayerShooting.cs`)

`Assets/_Project/_Scripts/Units/Player/PlayerShooting.cs`

- Munição: `magazineSize` (12), `reserveAmmo` (48), `currentAmmo` começa cheio.
- `OnReload` (Input System) → `TryReload()` → coroutine que dura `reloadDuration` (2.33s = duração do clip a 30 fps) e chama `ViewmodelAnimator.PlayReload()`. Cada tiro chama `PlayFire()`.
- Bloqueios: não atira durante o reload; não recarrega com pente cheio ou sem reserva.
- `autoReload`: atirar com pente vazio inicia o reload.
- `OnDisable` cancela o reload (troca de arma).
- Propriedades públicas para HUD: `CurrentAmmo`, `ReserveAmmo`, `IsReloading`.

### Input

- Action `Reload` (Button, tecla R) no map `Player` do `InputSystem_Actions`.
- No `Player Input` do `Player.prefab` (modo Invoke Unity Events): `Fire → PlayerShooting.OnFire`, `Reload → PlayerShooting.OnReload`.
- Bug corrigido: `OnFire` estava ligado em `Look` (atirava ao mexer o mouse) e `OnReload` em `Interact`. Os eventos do Player Input são ligados por ID da action — conferir pelo nome, não pela posição na lista.

### Animators

Regra: **um Animator Controller por rig**, ambos com a mesma estrutura e parâmetros.

- Controllers: `Assets/_Project/Animations/AC_Arms.controller` e `AC_Gun.controller`.
- Montados automaticamente por **Tools > Amidst Doubts > Setup Viewmodel Animators** (`_Scripts/Editor/ViewmodelAnimatorSetup.cs`), que também configura os FBX (sem câmera/luz do Blender, Loop Time só em Idle e Walk, clips renomeados para `Arms_*` / `Gun_*`). Rodar de novo sempre que reexportar os FBX.
- Parâmetros: `Moving` (bool), `Fire` (trigger), `Reload` (trigger).
- States: `Idle` (default) ⇄ `Walk` via `Moving`; Any State → `Fire` (reinicia a cada tiro); Any State → `Reload`; `Fire`/`Reload` → `Idle` no fim do clip.
- Runtime: `ViewmodelAnimator.cs` recebe os dois Animators, atualiza `Moving` a partir de `PlayerController.IsMoving` e expõe `PlayFire()` / `PlayReload()`, chamados pelo `PlayerShooting`.

### Clips (30 fps)

| Clip | Frames | Loop |
|---|---|---|
| Idle | 75 | sim |
| Walk | 26 | sim |
| Fire | 16 | não |
| Reload | 70 (≈ 2.33s = `reloadDuration`) | não |

### Juntando as animações do curso

O `4.7_Creating_the_Reload_Animation.blend` já contém todas as actions das aulas 4.3–4.7 (fake user). No idle e no walk só a arma é animada — os braços seguem via constraints —, então é preciso fazer **bake visual** dos dois rigs juntos, clip por clip, antes de exportar. Armadilhas do arquivo do curso:

- Bones de deform ficam na bone collection oculta `Layer 24`: tornar visível antes do bake, senão ficam de fora.
- A mesh `gun` tem `hide_select` ligado: desligar, senão fica fora do export por seleção.

Resultado do bake: `exported/FPS_All_Animations_Baked.blend` → `SK_FP_Arms_All.fbx` e `SK_Gun_All.fbx` (export com All Actions, só as actions baked no arquivo). Na Unity eles substituem o conteúdo de `Models/SK_FP_Arms.fbx` e `Models/SK_Gun.fbx`, mantendo os `.meta` (GUIDs) para não quebrar o prefab.

---

## 4. Status

### Feito

- Export da arma com mesh (Make Local no `Gun.blend` + Visible Objects).
- Ammo e reload no `PlayerShooting`.
- Action `Reload` e eventos do Player Input corrigidos.
- Bake e export de Idle, Walk, Fire e Reload em um FBX por rig; FBX substituídos em `Models/` mantendo GUIDs.
- `ViewmodelAnimator` + menu de setup dos controllers.

### Em andamento

- Rodar o menu de setup na Unity, adicionar o `ViewmodelAnimator` ao Player com os dois Animators e testar.

### Falta

- HUD de munição.
- Opcional: Animation Event no fim do clip chamando `FinishReload()` em vez do timer.
- `Interact` (E) não precisa de evento no Player Input: o `PlayerInteractor` lê a action direto pelo `InputActionReference`.
