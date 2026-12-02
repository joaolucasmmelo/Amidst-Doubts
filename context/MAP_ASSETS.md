# Assets Modulares do Mapa

Documento de design e status do kit modular usado para montar o mapa (paredes, pisos, portas, escadas, props). As peças são geradas por scripts Python do Blender, com medidas fixas, e exportadas em FBX para a Unity.

---

## 1. Ideia geral

- O mapa é montado na Unity encaixando peças de um **kit modular** numa grade fixa, como blocos de Lego.
- Cada peça é gerada por um **script Python do Blender** (`blender -b --python build_kit.py -- <args>`). Mudar uma medida e regenerar o kit inteiro leva poucos minutos.
- Antes da arte, o layout pode ser feito em **blockout** com o ProBuilder (já instalado no projeto), para testar se o mapa funciona antes de gastar tempo com as peças finais. Depois os cubos são trocados pelas peças do kit.
- O primeiro uso previsto é o **Build Test House** (casa de teste para os inimigos, ver [ENEMY_SYSTEM.md](ENEMY_SYSTEM.md)).

## 2. O que entra no kit

Peças geométricas com medida exata:

- **Paredes:** lisa, com porta, com janela, meia parede, canto interno, canto externo, ponta.
- **Piso e teto:** placas de grade.
- **Portas:** batente fixo e folha separada (para abrir por script).
- **Circulação:** escada, degrau, rampa, corrimão.
- **Acabamento:** rodapé, moldura, viga, pilar.
- **Props simples:** caixa, prateleira, mesa, cadeira, cama, armário, tábuas pregadas em janela.

Fora do kit, pegar pronto: coisas orgânicas ou esculpidas (estátua, cadáver, árvore detalhada) e texturas pintadas à mão.

## 3. Regras do kit

| Regra | Valor (a decidir) |
|---|---|
| Largura padrão da parede | 2 m ou 4 m |
| Altura do andar | ~3 m |
| Espessura da parede | ~0,2 m |
| Vão da porta | tem que passar o player e o Hollow (cápsula + margem) |
| Pivô | no canto inferior da peça, para snapping na grade |
| Escala | 1 unidade = 1 m, Apply Scalings FBX All (igual ao [WEAPON_SYSTEM.md](WEAPON_SYSTEM.md)) |

- **UVs em escala real** (mesmo texel density em todas as peças), para a textura não esticar nem mudar de tamanho entre peças.
- **Colliders simples:** malha `UCX_<peça>` ou Box Collider na Unity. Não usar a malha visual como collider.
- **LODs** só se o desempenho pedir.
- **Nomes:** `SM_Wall_4m`, `SM_Wall_Door_4m`, `SM_Wall_Window_4m`, `SM_Wall_Corner_In`, `SM_Floor_2x2`, `SM_Stairs_3m`, `SM_Prop_Crate`…
- **Encaixe na Unity:** grid snapping (segurar Ctrl ao mover) com o passo igual ao da grade do kit.
- Portas e corredores precisam funcionar com o NavMesh e as zonas/salas dos inimigos (map bake no ENEMY_SYSTEM.md).

## 4. Texturas e materiais

- Texturas **CC0 gratuitas** de ambientCG ou Poly Haven (madeira, gesso, azulejo, concreto, metal).
- Mapas Unity-style: albedo, normal (Non-Color), metallic e smoothness (no Blender, smoothness invertido vira roughness, como na pistola).
- Poucos materiais compartilhados entre muitas peças (um "gesso", um "madeira de piso", etc.) em vez de um material por peça.
- Variação e sujeira podem vir depois com decals na Unity.

## 5. Processo

1. Definir **estilo e lista**: por exemplo, "casa abandonada anos 80, gesso descascado, piso de madeira, 2 andares". Juntar imagens de referência.
2. Fechar as **medidas da grade** (tabela da seção 3).
3. Gerar um **primeiro lote pequeno** (5 ou 6 peças) e conferir com renders.
4. **Testar no `_Sandbox`** montando um cômodo; ajustar medidas e aparência.
5. **Expandir o kit** com o mesmo script.

Arquivos: script e `.blend` fonte fora do repo (como os modelos do player em `Desktop/AFAP`); FBX e texturas vão para `Assets/_Project/Models/Environment/` (pasta a criar). Ao substituir um FBX, manter o `.meta` para não perder o GUID.

---

## Status

### Onde paramos

**Estilo decidido:** casa vitoriana (~1900), abandonada há anos (papel descolando, manchas, pó, móveis cobertos). Grade e medidas: as do gerador da casa ([MAP_DESIGN.md](MAP_DESIGN.md)).

**Etapa 1 feita (não testada): materiais na casa gerada.**
- Texturas CC0 do ambientCG em `Textures/House/<Asset>/` (BaseColor, Normal GL, MetallicSmoothness com smoothness = 1 − roughness no alfa), ver `Textures/House/CREDITS.md`. Papel damasco gerado por script em 6 cores (`Textures/House/Damask/`), com relevo e brilho do Wallpaper001A.
- `Editor/HouseMaterials.cs`: cria os materiais URP Lit em `Materials/House/M_House_<Nome>.mat` sob demanda, com tiling = 1 / metros cobertos pela textura (os UVs do ProBuilder são em metros).
- `HouseBuilder`: tabela `RoomStyles` (piso e parede por cômodo). Cada face de parede recebe o papel do cômodo para onde ela olha (fora: gesso descascando); lajes: piso em cima, teto de gesso embaixo; escadas, corrimões, portas falsas, mesa, mesa de costura e folhas de porta em madeira.
- Hall mármore xadrez + damasco verde; estar/jantar/escritório taco + damasco vinho/mostarda/azul-petróleo; cozinha e despensa xadrez + gesso descascando; banheiros azulejo + gesso manchado; serviço madeira gasta + gesso descascando; quartos e corredor de cima madeira gasta + damasco (criança rosa).

Primeira impressão do usuário: texturas "não ficaram legais" (sem prints ainda). Resposta: acabamento.

**Etapa 1b feita (não testada): acabamento.**
- `HouseBuilder.BuildTrims` (grupo `Level/Trims`, sem collider): rodapé de 16 cm em todas as paredes por dentro de cada cômodo, interrompido nas portas, vãos e sobre o buraco da escada; moldura (alisar) de 10 cm em volta de cada porta (1,2 × 2,2 m), vão (2 × 2,5 m) e porta falsa, dos dois lados.
- Texturas novas: `PaintedWood008C` (ambientCG, madeira escura gasta) para rodapé e moldura (`Trim`); `wooden_panels` (Poly Haven, CC0, 2 × 5 almofadas) nas folhas de porta (`DoorLeaf` nas portas do prefab, UV 0–1; `DoorLeafBlock` nas portas falsas, UV em metros); `dark_paneled_wood` (Poly Haven) baixada para lambri (`Wainscot`, ainda não usado).
- Candidato guardado: `decrepit_wallpaper` (Poly Haven), papel de parede real envelhecido, caso o damasco gerado não agrade.

**Correções após o teste:** paredes agora são cortadas em toda divisa de cômodo (`RoomBreaks`/`SplitWall`), então cada face de cada trecho olha para um cômodo só e pega o papel dele (antes uma parede reta comprida pegava a textura de um cômodo só do lado de lá). Área de serviço e exterior com tijolo aparente (`red_brick_plaster_patch_02`, Poly Haven, material `BrickPlaster`, 1,2 m) no lugar do gesso descascando.

**Papel de parede:** ambientCG e Poly Haven não têm papel vitoriano estampado bonito (o `quatrefoil_jacquard_fabric` tem a estampa só no relevo; o `decrepit_wallpaper` é liso). ShareTextures tem papéis estampados ("Custom CC0"), mas proíbe download automatizado: só baixando à mão. Opção proposta: padrões de William Morris (vitorianos, domínio público) do Wikimedia Commons, recortados em repetição sem emenda e envelhecidos.

**Papéis novos (no lugar do damasco gerado, que foi apagado):** "Wallpaper 6" do ShareTextures (baixado à mão pelo usuário, damasco envelhecido azul-petróleo) em 6 cores de fundo (`Textures/House/Victorian/`, só o fundo muda de cor, estampa e manchas iguais); um padrão estilo William Morris recortado de uma foto em repetição sem emenda (`Textures/House/Morris/`, fonte da foto a confirmar). Hall azul-petróleo, estar vinho, jantar mostarda, escritório e costura Morris, casal verde, criança rosa, corredor de cima cinza, hóspedes azul-petróleo. A pasta `Assets/texturesss` (originais baixados) pode ser apagada depois de conferir.

Ferramentas em `SourceArt/House/` (Python com Pillow/numpy, rodar com `python -I`): `prepare_textures.py` (zip do ambientCG → BaseColor/Normal/MetallicSmoothness), `prepare_polyhaven.py` (mesmo, baixando do Poly Haven), `recolor_wallpaper.py` (troca a cor do fundo de um papel de dois tons) e `pattern_tile.py` (acha a repetição de uma foto de estampa por autocorrelação e recorta um ladrilho sem emenda).

**Etapa 2 feita (não testada): iluminação de terror.**
- `SetupSceneLighting` (Build House): desliga a `Directional Light`, ambiente Flat quase preto azulado, sem skybox, reflexo 0,15, névoa exponencial escura (densidade 0,09). Raiz `HouseLighting` com `World/PlayerNearLight.cs`: luz pontual fraca presa à câmera (estilo RE7: alcance 3,5 m, intensidade 0,5, sem sombra), ajustável ao vivo.
- `Lamps` (tabela no `HouseBuilder`, grupo `Level/Lights`): luzes práticas quentes por cômodo, com `CandleFlicker` nas que piscam (lavabo e cozinha piscando forte, como lâmpada morrendo), sombra suave só no hall, jantar, escritório e costura (limite de 4 luzes por objeto e atlas de sombras). Despensa, banheiro de cima e escada de serviço ficam sem luz própria (só a luz do player). Cada luz tem uma cúpula que brilha (`HouseMaterials.GetGlow`, placeholder até ter luminárias).

**Lambri (não testado):** `WainscotRooms` (hall, jantar, escritório, quarto do casal): painel `dark_paneled_wood` de 1 m na base das paredes (1,5 cm de relevo, atrás do rodapé e das molduras) com um friso (`ChairRail`, madeira `Trim`) em cima. Mesmos trechos do rodapé (desvia de portas e vãos).

**Arranjo feito à mão na cena e passado para o gerador (2026-12-02):**
- Luzes: posições e forças do usuário na tabela `Lamps` (agora a altura é a da própria luz; a cúpula fica 15 cm acima no teto ou abaixo em abajur), incluindo luzes novas na escada de serviço (embaixo e no patamar), no banheiro de cima (fracas, 0,1), uma a mais no quarto do casal e uma sobre o buraco da escada no corredor de cima. As do corredor de cima estão com força 10 (valor escolhido no Inspector; antes o `CandleFlicker` sobrescrevia no Play), conferir.
- Escadas: degraus de verdade (`ShapeGenerator.GenerateStair`, ~20 cm, 16 por andar, sem collider, lidos pelo bake do NavMesh; `agentClimb` 0,4) por cima da rampa, que virou só collider (`StairsRamp`, sem renderer) para o player subir liso. (Hollows não subirem a escada: é o território, a escada do hall é fronteira Front ↔ Upper.)
- Lido da cena com `SourceArt/House/scene_layout.py` (`python -I scene_layout.py <cena> [filtro de caminho]`, lista posições e limites do que está sob o Level): cômodos e portas iguais à planta; uma parede (`Wall_Z10`) 6 cm abaixo, ignorada.

**Etapa 3 em andamento: móveis (modelos prontos do Poly Haven, CC0).** Em vez de gerar no Blender, usamos modelos de artista do Poly Haven, que tem um conjunto vitoriano/gótico: cama, armário e cômoda góticos, mesa de centro gótica, console e criado-mudo clássicos, cristaleira, sofás, poltrona, cadeira de balanço, cadeira de jantar, mesas, estante gasta, relógio de pêndulo, lustres, espelho e moldura ornamentados, roca de fiar, cama de ferro velha, lampião a óleo. Não tem banheira, pia, fogão antigo nem piano.
- `SourceArt/House/prepare_ph_model.py <download> <Models/Furniture> <id>...`: baixa o FBX 1K e os mapas JPG e converte (BaseColor, Normal, MetallicSmoothness) em `Models/Furniture/<id>/` (~2 MB por modelo). Créditos em `Models/Furniture/CREDITS.md`.
- `Editor/FurnitureSetup.cs` (**Tools > Amidst Doubts > Setup Furniture**): FBX sem materiais importados, material URP `Materials/Furniture/M_<id>` (via `HouseMaterials.SetupLit`), prefab `Prefabs/Furniture/<id>.prefab` com `BoxCollider` em volta.
- `HouseBuilder.Furniture` (modelo, cômodo, x, z, giro) → `Level/Furniture`, apoiado no chão (`PlaceOnFloor`); faz o Setup sozinho se faltar o prefab.
- Teste com `GothicBed_01` confirmado (frente dos modelos = +Z na Unity). Depois: 22 modelos (43 MB), tabela `Furniture` por cômodo com (modelo, cômodo, x, z, giro, altura da base — `Hang` = pendurado no teto —, escala). Sala: sofá, mesa de centro, 2 poltronas, relógio, lustre, moldura no lugar do quadro da pista (o bloco do `ExamineText` fica invisível). Jantar: mesa esticada para 76 cm, 4 cadeiras, cristaleira, lustre. Hall: console, espelho, lampião. Escritório: 2 estantes, poltrona, lampião na mesa. Cozinha: mesa; despensa: estante. Empregada: cama de ferro. Corredor de cima: console, quadro. Criança: cama de ferro, cadeira de balanço. Casal: cama gótica, criado-mudo, armário, cômoda, lampião sobre o cofre. Hóspedes: cômoda. Costura: roca, lampião na mesa.
- Modelos com vários conjuntos de textura (cristaleira, moldura, lampião) ganham um material por conjunto, casado pelo nome do material no FBX; alfa vira recorte (cutout), conjuntos "glass" ficam transparentes; slots `_glass` sem textura usam o vidro `M_Glass`. Lustre substitui a cúpula placeholder de luz de teto próxima, lampião a de luz baixa.
- Build House refaz os prefabs dos móveis listados toda vez (pega mudanças de textura/setup).
- **Cômodos vazios mobiliados (2026-12-02, não testado na Unity):** +16 modelos (38 no total), tabela `Furniture` com `KitchenTableTop`/`NightstandTop`/`WashstandTop` para peças em cima de móveis. Cozinha: tábua e panela na mesa, 2 banquinhos, guarda-louça alto (parede norte), aparador (parede leste). Despensa: nada novo (ver Bake Map abaixo). Lavabo e banheiro de cima: lavatório (criado-mudo pintado com jarro e bacia de latão) e espelho na parede leste, balde; banheiro também com cesto de roupa e banquinho, **metade oeste livre para uma banheira** (Poly Haven não tem banheira, privada nem pia). Empregada: criado-mudo e cadeira. Hóspedes: cadeira. Criança: criado-mudo com despertador, pato de brinquedo, cesto.
- **Ajustes feitos à mão copiados para o builder (2026-12-02):** lampião do hall, roca de fiar (outra posição, virada para o norte), foto rasgada com 0,6 m de largura; itens em cima dos móveis (tabela `ItemPickups` ganhou altura do pivô, `OnFloor` = no chão) e a Brass Key na estante da despensa. Antes de rodar Build House de novo, copiar para as tabelas qualquer ajuste novo feito à mão no `Level` (scripts de comparação: `scene_layout.py`).
- **Erros do Bake Map corrigidos (2026-12-02, não testado):** (1) a despensa tem 1,8 m de largura; a estante na parede leste a cortava em duas ilhas de NavMesh menores que `minRegionArea` (2 m²), descartadas: a despensa ficava sem chão, a seed dela caía no chão do quarto da empregada ("Pantry e MaidRoom share the same floor", já existia no HEAD: MaidRoom com 0 células) e o lado da porta da cozinha ficava fora de cômodo ("SideB of passage 'Door'"). Estante foi para a parede sul (15; 12,39; virada para a porta), Brass Key junto (15,021; 1,284; 12,461), Hollow da despensa para (15; 13,8); barril/caixote/cesto saíram. Regra: nada nas paredes compridas da despensa. (2) "NavMesh goes through 'ItemBox'": o baú novo tem 47 cm, abaixo da altura de degrau do agente, e o NavMesh subia nele; o prefab `ItemBox` ganhou `NavMeshModifierVolume` Not Walkable (margem 0,15, igual aos móveis). Hollows da sala de jantar e do banheiro movidos à mão copiados para `HollowSpawns`.
- **Tools > Amidst Doubts > Rebuild House Furniture:** troca só `Level/Furniture` (e os quadros-pista) pela tabela, salva e roda o Bake Map; o resto da casa fica intacto. **Place Clue Pictures:** desenho de giz na moldura do quarto da criança (textura gerada por `SourceArt/House/make_clue_textures.py`) e a foto rasgada na mesa de costura (foto real escolhida pelo usuário em `Textures/Props/T_Clue_TornPhoto.png`; o script só a refaz com `--photo`).
- Cofre agora segue `SafeCenter`/`SafeFront` (movido pelo usuário para a parede oeste, porta para leste): porta, chave escondida e câmera do puzzle juntos. "Show Rooms" do `Map` mantém o estado anterior (padrão desligado) e o Build House não seleciona mais o `Level` (o NavMesh só aparecia por estar selecionado).

**Efeito PS1 (não testado):** `Shaders/PS1Screen.shader` numa *Full Screen Pass* da URP (depois do pós-processamento, antes da UI: textos de interface ficam nítidos): pixelização em N linhas e redução de cores por canal com dither Bayer 4×4 em sRGB. `World/PS1Effect.cs` liga o efeito na cena (globais `_PS1Strength/_PS1Lines/_PS1ColorSteps/_PS1Dither`, ajuste ao vivo); cenas sem o componente ficam normais. Padrão mais suave que o console: 360 linhas, 40 tons, dither 0,5 (PS1 real: 240, 32, 1). `Editor/PS1EffectSetup.cs` (**Setup PS1 Effect**, chamado pelo Build House) cria `Materials/PostFX/M_PS1Screen` e adiciona o pass a todo `UniversalRendererData` (uma vez). Etapa 2 possível: tremor de vértices e textura sem correção de perspectiva (shader de material), texturas sem filtro.

Próximo: ver prints; ajustar móveis; (antigo:) lambri na metade de baixo das paredes de alguns cômodos; iluminação de terror; móveis no Blender.
