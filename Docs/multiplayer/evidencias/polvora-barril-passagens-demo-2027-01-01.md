# Pólvora, barril, passagens na borda, Mechas e demonstração (01/01/2027)

Protocolo 104. Development build Windows, servidor dedicado e dois clientes na mesma máquina, sem perda de pacote. Arquivos brutos ficaram fora do repositório.

| Cenário | Comando | Resultado |
| --- | --- | --- |
| Duas trilhas de pólvora separadas | `smoke_arenas.py --passages` e `--passages --offline` | Só a trilha atingida queimou, nos três peers e offline |
| Passagem horizontal e vertical numa fase do criador | o mesmo | Jogadores e fogo deram a volta; as aberturas fecharam no Sudden Death com o mesmo estado nos três peers |
| Passagem da 3-2, sala 1 | `smoke_full_clients.py --scene Stage_3-2 --coop-world --rendered --extra-args="-campaign-probe passage"` | Dono, servidor e observador cruzaram num salto só (5,56 para -7,4) |
| Barril da 3-4 com bomba na Power Glove | o mesmo com `Stage_3-4` e `glove` | Bomba voou para o lado do olhar, os dois jogadores ficaram achatados nas duas telas e se soltaram |
| Mechas da 1-6 com a folha do MechaBomber | o mesmo com `Stage_1-6` e `-r06-bosses` | Terminou sem exceção; branco, preto e dourado conferidos nas imagens |
| Demonstração da tela de título | `-campaign-probe demo`, um processo | Enter voltou ao título; a segunda acabou sozinha após 45 s; save idêntico |

Achado: o observador via o outro jogador varrer a sala ao cruzar a borda. `PlayerNetworkTransform` agora interpola pela abertura (`StageEdgePassages.TryBlend`). A pose de arremesso prevista não cobre mais a de esmagado.

A demonstração é só desta máquina, com quatro COMs: não começa em sala, com chat ou diálogo aberto, nem em batch.

## Limites

- Sem três ou quatro clientes, WAN, perda de pacote, Android, PortMaster, Linux, macOS ou PS5.
- Inimigos que cruzam uma passagem de fase criada não foram observados com peers.
- Na execução da 1-6 a morte e o atordoamento das Mechas só foram conferidos por teste EditMode e imagens de um em um segundo.
- A demonstração usa só arenas do Battle Mode, pois não há COM que jogue as fases do Normal Game. Convite de sala recebido durante ela não foi testado.
