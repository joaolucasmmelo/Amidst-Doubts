# Sistema de Arma, Viewmodel e Reload

Documento de design e status da arma em primeira pessoa (braços + pistola), do pipeline Blender → Unity e do sistema de recarga. Branch: `feature/enemy-ai`.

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

## 4. Pipeline novo: braços com luva + pistola

Substitui os arquivos do curso. Fontes no repo, em **`SourceArt/Player/`** (fora de `Assets`, a Unity não importa; `.blend`, `.fbx` e `.png` no Git LFS). Cópia original em `Desktop/AFAP/Player/Models/` no PC de casa:

- `FP_Arms_Gloved.blend`: `FP_Arms_Rig` (braços com luva, IK nas mãos) e `Pistol_Rig` (gun_root, slide, mag, trigger). As mãos seguem a arma: `hand_ik.R` com Child Of no `gun_root`, `hand_ik.L` com Child Of no `mag`.
- Cada animação é um par de actions: `Pistol_X` (Pistol_Rig) e `Arms_Pistol_X` (FP_Arms_Rig), com slot com o nome do rig. As Base (`Pistol_Base`, `Arms_Pistol_Base`) são só a pose de partida e não são exportadas.
- Scripts ao lado: `fp_arms_controls.py`, `fp_arms_finger_limits.py`, `Pistol/pistol_controls.py`, `Pistol/pistol_limits.py` (formas e limites dos ossos), `viewmodel_bake.py` e `viewmodel_export.py` (export).

### Export (2 passos, Blender em background)

Rodar de dentro de `SourceArt/Player/`, com a pasta `exported/` já criada (`blender` = `"C:/Program Files/Blender Foundation/Blender 5.2/blender.exe"`):

```
blender -b --disable-autoexec FP_Arms_Gloved.blend --python viewmodel_bake.py -- exported/FP_Pistol_Viewmodel_Baked.blend
blender -b --disable-autoexec exported/FP_Pistol_Viewmodel_Baked.blend --python viewmodel_export.py -- arms exported/SK_FP_Arms_Pistol.fbx
blender -b --disable-autoexec exported/FP_Pistol_Viewmodel_Baked.blend --python viewmodel_export.py -- gun exported/SK_Pistol.fbx
```

- O **bake** toca cada par junto (as mãos dependem da arma), grava a pose final em keys e remove as constraints. Antes de cada par volta para a pose Base, então canais sem key ficam na pose Base. A duração do clip é a da action da arma. O arquivo fonte nunca é salvo.
- O **export** gera um FBX por rig só com as actions dele (Apply Scalings FBX All, -Z Forward / Y Up, sem leaf bones, All Actions). Liga a seleção das malhas, porque `hide_select` deixava a malha fora do FBX.
- Clips na Unity: `FP_Arms_Rig|Arms_Pistol_X` e `Pistol_Rig|Pistol_X`.

### Clips (30 fps)

| Clip | Frames | Loop | Obs. |
|---|---|---|---|
| Idle | 60 | sim | |
| Walk | 40 | sim | |
| Run | 30 | sim | arma levantada; atirar sai da corrida |
| Stop | 18 | não | Run → Stop → Idle |
| Alert_Idle | 50 | sim | depois de atirar; volta ao Idle após um tempo sem atirar |
| Alert_Walk | 50 | sim | variante andando do alerta |
| Fire | 10 | não | camada **aditiva**; referência = frame 10 (frame 1 já tem o slide atrás) |
| Reload | 110 | não | 3,67 s: `reloadDuration` precisa mudar de 2,33 para 3,67 |

---

## 5. Status

### Feito

- Export da arma com mesh (Make Local no `Gun.blend` + Visible Objects).
- Ammo e reload no `PlayerShooting`.
- Action `Reload` e eventos do Player Input corrigidos.
- Bake e export de Idle, Walk, Fire e Reload em um FBX por rig; FBX substituídos em `Models/` mantendo GUIDs.
- `ViewmodelAnimator` + menu de setup dos controllers.

### Onde paramos

Viewmodel novo (braços com luva + pistola) **na Unity e testado** no `_Sandbox`: Idle, Walk, Run, Stop, Alert_Idle, Alert_Walk, Fire (camada aditiva) e Reload.

- ✅ Materiais: **Tools > Amidst Doubts > Setup Viewmodel Materials** (`M_FP_Gloves`, `M_FP_Sleeves`, `M_Pistol` em `Materials/Player/`).
- ✅ Player: `ViewmodelHolder` em 0,0,0; `SK_Pistol` filho de `SK_FP_Arms_Pistol`, Transform zerado; Animators com `AC_Arms_Pistol` / `AC_Pistol`.
- ✅ **Tools > Amidst Doubts > Setup Viewmodel Animators** gera os controllers. Rodar de novo sempre que reexportar os FBX ou mudar algo no script (mudanças feitas direto no Animator são apagadas). Import **sem compressão de animação** (a redução de keyframes apagava as tremidas do alerta). Volta do alerta: `AlertFadeOut` 0.25 s no topo do script.
- ✅ Corrida: ação `Sprint` (Shift / L3), `PlayerController.IsSprinting` (segurando, andando para frente), `sprintSpeed` 7, `BlockSprint(seg)`. Atirar bloqueia a corrida por `sprintBlockAfterShot` (0,6 s); o reload, pela duração dele.
- **Mira e precisão (feito, falta testar):** ação `Aim` (botão direito / gatilho esquerdo) no `InputSystem_Actions`, lida pelo `PlayerShooting` (pelo Player Input, sem evento no Inspector). Segurando: zoom da câmera do FOV dela até `aimFieldOfView` 50 em `aimTime` 0.15 s (SmoothStep), sem correr; não mira recarregando, agarrado ou em menu. A arma fica na pose de alerta enquanto mira (`ViewmodelAnimator`). **Espalhamento**: cada tiro sai num ponto qualquer de um cone (`SpreadDirection`, uniforme no disco), meio-ângulo `CurrentSpread` = `hipSpread` 2.5° (quadril) → `aimSpread` 0.6° (mirando, nunca 0) + `moveSpread` 1.5° andando na velocidade cheia (`fullMoveSpeed` 4 m/s; metade mirando) + espalhamento dos tiros (`shotSpread` 1.2° por tiro, até `maxShotSpread` 4°, volta `shotSpreadRecovery` 5°/s). **Mira na tela** (`Units/Player/Crosshair.cs`, criada sozinha pelo `PlayerShooting` num canvas overlay): quatro traços em cruz sem centro (`length` 10 px, `thickness` 2, `minGap` 3); a abertura é o cone real na tela (`tan(spread)/tan(FOV/2)` × meia altura da tela), então fecha ao mirar e abre andando e atirando; some em menu e agarrado.
- **Tremor da mira por ruído no tempo (geração procedural do trabalho final, branch `feature/procedural-generation`, 2026-12-08, feito, falta testar):** `Units/Player/AimNoise.cs` (o `PlayerShooting` adiciona sozinho). Desvio da mira = fBm (3 camadas de Perlin, `frequency` 0.45, `lacunarity` 2.2, `gain` 0.5) × amplitude em graus: `baseSway` 0.35 + `hurtSway` 1.4 × ferido (começa em `hurtFromLives` 3 vidas: 3 → 25%, 2 → 62%, 1 → 100%) + `breathSway` 1.6 × fôlego (sobe em `breathBuildTime` 3 s correndo, volta em `breathRecoverTime` 4 s; ofegante o ruído também fica mais rápido, `breathSpeedUp`) + `recoilSway` 1.2 × coice (`Kick()` a cada tiro, some em 0.5 s). Do quadril × `hipFactor` 1.3; mirando parado a mão firma em `steadyTime` 1 s até `steadyFactor` 30% (o tiro zera a firmeza). **Mudado (2026-12-08): quem treme é a câmera inteira, não a mira.** O `PlayerCamera` (no `CameraHolder`, pai do `ViewmodelHolder` com câmera e braços) soma `AimNoise.Offset` ao giro da visão a cada frame, sem guardar no yaw/pitch do mouse: o jogador briga com o balanço. A retícula fica fixa no centro, o tiro sai reto da câmera já desviada (o espalhamento vem em volta) e a arma balança junto por ser filha da câmera (o `WeaponSway` não aplica mais o tremor; `AimNoise.Apply` ficou sem uso). Novo `aimFactor` (multiplica o balanço mirando, antes de firmar; padrão 1). **Coice direcional:** cada tiro soma um impulso `recoilKickUp` 1,8° para cima e até `recoilKickSide` 0,4° para um lado ao `Offset`, que volta sozinho (`recoilReturnTime` 0,18 s, exponencial) e acumula em tiros rápidos; o `recoilSway` antigo continua aumentando o ruído depois do tiro. Dica nova no guia de controles (pt/en). Ajuste: componente `AimNoise` no objeto do `PlayerShooting` em Play (some ao sair; copiar valores para o prefab).
- **Tiro instantâneo (feito, falta testar):** `ViewmodelAnimator.PlayFire` manda a camada Fire direto para o primeiro frame do clip (`Animator.Play("Fire", camada, 0)`), sem transição nem esperar o trigger; a transição do controller também ficou com duração 0. A pose de alerta embaixo continua entrando em `fireToAlertBlend` (0.06 s; 0 = instantâneo também). No `Pistol_Fire` o coice só chega no pico no frame 3, por isso a importação corta os 2 primeiros frames (`FireSkipFrames` no `ViewmodelAnimatorSetup`): o clip começa no pico.
- ✅ Alerta: cada tiro liga o `Alert` por `alertDuration` (5 s) e leva a camada base para Alert_Idle/Alert_Walk em `fireToAlertBlend` (0,06 s), então o coice sai sempre da pose apontada; correr desliga o alerta na hora.
- ✅ `reloadDuration` = 3,67 s (clip de 110 frames).
- **Máquina nova:** os fontes do Blender estão no repo em `SourceArt/Player/` (`FP_Arms_Gloved.blend` com as texturas embutidas, `Pistol/`, scripts). Para mexer nas animações: abrir o `.blend` no Blender 5.2, salvar, rodar o bake e o export (seção 4) e copiar os dois FBX de `SourceArt/Player/exported/` (ignorada pelo git) para `Assets/_Project/Models/`, por cima dos atuais. Depois, **Setup Viewmodel Animators**.

- **Weapon sway (feito, falta testar):** `Units/Player/WeaponSway.cs` no `SK_FP_Arms_Pistol` (**Tools > Amidst Doubts > Setup Weapon Sway**; não no `ViewmodelHolder`, porque a `MainCamera` está dentro dele e balançaria junto). Mede o quanto a câmera girou no frame (graus/s, no espaço dela) e arrasta braços e arma contra o giro: rotação `swayAmount` 0.02°/(°/s) até `maxSway` 6°, inclinação para dentro da curva `tiltAmount` 0.015, deslize `shiftAmount` até `maxShift` 3 cm; volta por uma mola (`frequency` 6 Hz, `damping` 0.55, um pouco de balanço). Soma por cima das animações. **Inércia do movimento** no mesmo script (no lugar do bob, que as animações Walk/Run já fazem): a arma fica para trás do movimento real do corpo (posição do player por frame; para a direita → arma à esquerda `moveShift` 0.6 cm por m/s; para a frente → recua `moveShiftForward` 0.4 cm por m/s; até `maxMoveShift` 3.5 cm; inclina `moveTilt` 0.8°/(m/s) para o lado do movimento), numa mola própria mais lenta (`moveFrequency` 2.2 Hz, `moveDamping` 0.7): ao parar volta acelerando e freando, passando de leve do meio. Os alvos das duas molas passam por um `SmoothDamp` antes (`moveEaseTime` 0.25 s, `lookEaseTime` 0.08 s): o corpo para na hora, e sem isso a volta começava num tranco.

Próximos passos:
1. Coice e balanço procedurais no `PlayerCamera` (o bob ao andar pode entrar no `WeaponSway`).
2. Apagar os antigos `SK_FP_Arms`, `SK_Gun`, `AC_Arms`, `AC_Gun` (e o pipeline do curso nas seções 1 a 3) depois de confirmar que nada mais usa.
3. Talvez: animação de agarrão (Grab) dos braços, equip/holster, reload vazio.

### Falta

- HUD de munição.
- Opcional: Animation Event no fim do clip chamando `FinishReload()` em vez do timer.
- `Interact` (E) não precisa de evento no Player Input: o `PlayerInteractor` lê a action direto pelo `InputActionReference`.
