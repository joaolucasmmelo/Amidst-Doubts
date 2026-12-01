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

Nada começado. Só a ideia e as regras acima. Próximo passo: decidir o estilo do lugar, o tamanho do mapa e as medidas da grade; depois gerar o primeiro lote de peças.
