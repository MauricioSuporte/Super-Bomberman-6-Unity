# Como investigar variantes do SB5 Recomp

Fonte consultada na revisão [143c7a1](https://github.com/MauricioSuporte/SuperBomberman5SNESRecomp/tree/143c7a167521242560ee176d6ad463756fd636c2). Se o projeto mudar, compare a revisão antes de reutilizar as conclusões.

## Separar geometria, atores e regras

Leia [BATTLE_VARIANTS.md](https://github.com/MauricioSuporte/SuperBomberman5SNESRecomp/blob/143c7a167521242560ee176d6ad463756fd636c2/docs/BATTLE_VARIANTS.md) e siga `build_layout` em [battle_variants_mod.c](https://github.com/MauricioSuporte/SuperBomberman5SNESRecomp/blob/143c7a167521242560ee176d6ad463756fd636c2/src/battle_variants_mod.c).

1. Para uma arena numerada a partir de 1 e uma variante de 0 a 3, o modo é `0x74 + 4 * (arena - 1) + variant`. A tabela em `$C6:0000 + (mode - 1) * 3` encaminha para o cabeçalho e seus handlers.
2. Os handlers 1 e 3 informam a camada de colisão via `FF.79`, com camada 2 por padrão. Os handlers 2, 6 e 7 associam mapas e tilesets com a operação `27` e seletores `0A/0B/0C`. Após descompressão, o índice é `16*y+x`. Uma célula zero ou com bit de atributo `0x80` é sólida.
3. Extraia separadamente os registros `22 P x y` do handler 4 para P1 a P5. Compare conjuntos de coordenadas, paredes, grupos de itens e locais das mecânicas. Uma mudança só nos atores já pode alterar radicalmente a partida.
4. Quando a área útil ocupar x de 1 a 13 e y de 1 a 11, subtraia 1 de cada eixo. No SB6 use `WorldSpawn` para converter a grade em `(x-7, 4-y)`. Confira orientação com um mapa assimétrico. Ao ler tilemaps em ordem crescente de Y, inverta a ordem das linhas antes de comparar com o desenho.
5. Projete seis posições para o SB6. Revise a ordem dos jogadores e distribua P5 e P6 em áreas de influência equivalentes. Recalcule os abrigos com os outros cinco lugares ocupados. Preserve a ideia tática da referência e use os recursos do projeto.

## O que significa uma quinta escolha

Na arena 1, a original e as três alternativas correspondem aos índices 0 a 3. Os códigos das alternativas são `4622`, `0413` e `0926`. A opção `0110` usa `choice_variant(4) = 0` e a regra de itens visíveis. Confira `items_supported` antes de generalizar. O mod mascara temporariamente os flags salvos e os restaura. No SB6 mantenha “Só itens” sem blocos e com os itens disponíveis desde o início. Para a arena 2 do SB6 foram desenhadas quatro alternativas próprias com bombardeio em todas as cinco escolhas.

Consulte [BATTLE_RULES.md](https://github.com/MauricioSuporte/SuperBomberman5SNESRecomp/blob/143c7a167521242560ee176d6ad463756fd636c2/docs/BATTLE_RULES.md) para distinguir Shuffle Spawn da formação da variante. A regra redistribui humanos e COM a cada rodada. No SB6 compare primeiro as posições sem embaralhamento e depois confirme que a permutação dos jogadores ativos respeita as posições possíveis.

## Menu e regressões

O mod abre a lista com A ou Start quando habilitado, navega com direções, cancela com B e confirma uma vez com A. Preserva o estado do menu para rollback. A prévia reconstrói as camadas gráficas da ROM fornecida pelo jogador, inclusive trilhos, esteiras e gelo, sem sprites de objetos móveis. A distribuição de blocos varia por partida. No SB6 mantenha a paleta esquemática do menu e sinalize a mecânica sem esconder os spawns.

Use [battle_variants_tests.c](https://github.com/MauricioSuporte/SuperBomberman5SNESRecomp/blob/143c7a167521242560ee176d6ad463756fd636c2/tests/battle_variants_tests.c) como referência de testes sintéticos para geometria, atores, regras, áudio, botão mantido e restauração. No SB6 teste também a fuga imediata com a bomba no próprio spawn e a concordância dos dois clientes com o servidor.
