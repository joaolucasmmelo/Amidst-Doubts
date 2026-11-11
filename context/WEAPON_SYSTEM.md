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

Hierarquia no `Player.prefab`:

```
Player
└── CameraHolder
    └── ViewmodelHolder
        └── SK_FP_Arms      (Animator: Arms_Animator)
            ├── arms
            ├── Arms_Rig
            └── SK_Gun      (Animator: Gun_Animator, Transform zerado)
```

---

## 3. Reload (`PlayerShooting.cs`)

`Assets/_Project/_Scripts/Units/Player/PlayerShooting.cs`

- Munição: `magazineSize` (12), `reserveAmmo` (48), `currentAmmo` começa cheio.
- `OnReload` (Input System) → `TryReload()` → coroutine que dura `reloadDuration` (2.33s = duração do clip a 30 fps) e dispara o trigger `Reload` em cada Animator do array `animators`.
- Bloqueios: não atira durante o reload; não recarrega com pente cheio ou sem reserva.
- `autoReload`: atirar com pente vazio inicia o reload.
- `OnDisable` cancela o reload (troca de arma).
- Propriedades públicas para HUD: `CurrentAmmo`, `ReserveAmmo`, `IsReloading`.

### Input

- Action `Reload` (Button, tecla R) no map `Player` do `InputSystem_Actions`.
- No `Player Input` do `Player.prefab` (modo Invoke Unity Events): `Fire → PlayerShooting.OnFire`, `Reload → PlayerShooting.OnReload`.
- Bug corrigido: `OnFire` estava ligado em `Look` (atirava ao mexer o mouse) e `OnReload` em `Interact`. Os eventos do Player Input são ligados por ID da action — conferir pelo nome, não pela posição na lista.

### Animators

Regra: **um Animator Controller por rig**.

- `Arms_Animator`: `Idle → Reload_Arms` (trigger `Reload`, Has Exit Time off) → `Idle` (Has Exit Time on, Exit Time 1).
- `Gun_Animator`: `Idle → Reload_Gun` (trigger `Reload`, Has Exit Time off) → `Idle` (Has Exit Time on, Exit Time 1).
- Os dois Animators (`SK_FP_Arms` e `SK_Gun`) no array `animators` do `PlayerShooting`.
- FBX: Rig = Generic, Avatar = Create From This Model; clips de reload com Loop Time desligado.

---

## 4. Status

### Feito

- Export da arma com mesh (Make Local no `Gun.blend` + Visible Objects).
- Ammo e reload no `PlayerShooting`.
- Action `Reload` e eventos do Player Input corrigidos.

### Em andamento

- Separar `Arms_Animator` / `Gun_Animator` (antes os dois usavam o mesmo controller, e só o Animator dos braços estava no array).
- Zerar o Transform do `SK_Gun` (estava com offset manual 0.129, -0.176, 0.434).

### Falta

- Testar reload em Play Mode (braços + arma sincronizados).
- HUD de munição.
- Opcional: Animation Event no fim do clip chamando `FinishReload()` em vez do timer.
- `Interact` (E) sem método ligado no Player Input — ligar ao `PlayerInteractor` se for o caso.
- Verificar `Assets/_Recovery/` (recuperação de crash da Unity) antes de commitar.
