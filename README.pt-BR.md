# AzerothPocket V1.1 — Auxiliar de Azeroth Survivors

**Idioma / Language / 语言 / Język / 言語：**  
[English](README.md) · [简体中文](README.zh-CN.md) · **Português (BR)** · [Polski](README.pl.md) · [日本語](README.ja.md)

> **Importante — Escopo e restrições:** **O modo cooperativo NÃO é suportado.** Para evitar impactar o equilíbrio do jogo, esta ferramenta destina-se **apenas ao uso local em modo solo**, para farm de equipamentos, testes de save e testes de habilidades. Não use em partidas cooperativas ou em qualquer modo compartilhado com outros jogadores.

Um auxiliar de memória pequeno (~170 KB), arquivo único, que basta dar dois cliques para abrir. Faz apenas três coisas: **alterar Ouro, Rerrolar e Banir**.

---

## Jogo e Requisitos

| Item | Detalhe |
| --- | --- |
| Jogo | Azeroth Survivors (Aethus, `wow.aethus.pl`) |
| **Versão verificada** | **v0.148.0 (Windows x64)** |
| Sistema | Windows 10 / 11 x64 |
| Runtime | **.NET Framework 4.8 (já embutido no Windows)** — não precisa instalar .NET 10 nem outro runtime |
| Outras versões | Não testadas; atualizações podem mudar offsets ou a estrutura do personagem |

---

## Recursos

- **Ouro** — substituir por qualquer número inteiro
- **Rerrolar** — compartilhado entre habilidades e equipamentos
- **Banir**
- **Abrir com dois cliques** — sem instalador e sem runtime extra
- **Sempre no topo** — mantém o auxiliar acima do jogo em tela cheia
- **Relocalizar** — reescaneia o personagem atual na memória
- **Gravar um campo** — pressione Enter dentro de uma caixa para gravar só aquele campo
- **Gravar os três** — clique em *Aplicar* para gravar os três de uma vez
- **Relocalização automática** — se o jogo reiniciou (PID mudou) ou o endereço ficou inválido, relocaliza e repete a gravação pendente
- **Verificação por leitura** — cada gravação é relida para confirmar; o resultado aparece só na barra de status, sem popups
- **5 idiomas** — English, 简体中文, Português (BR), Polski, 日本語; troque pelo botão no canto superior direito, ou deixe a primeira execução detectar o idioma do sistema (padrão: inglês)

---

## Como Usar

1. Inicie o jogo e **entre em uma partida** (a estrutura do personagem só existe durante a partida).
2. Dê dois cliques em `AzerothPocket.exe`. Marque *Sempre no topo* se jogar em tela cheia.
3. Aguarde a barra de status ficar verde: **"Localizado. Edite os valores e aplique."**
   - Se mostrar "Localizando…", aguarde alguns segundos.
   - Se mostrar "Personagem não encontrado…", entre em uma partida e clique em *Relocalizar*.
4. Digite os valores:
   - Clique em **Aplicar** para gravar os três campos, ou
   - Pressione **Enter** em uma caixa para gravar apenas aquele campo.
5. Confira a barra de status: *"Os três aplicados"* indica sucesso. Se a leitura divergir, veja abaixo.

---

## Se a Gravação Não Funcionar

Geralmente isso significa que o auxiliar travou na estrutura errada (a memória pode conter várias estruturas que passam na validação, inclusive restos de partidas anteriores).

1. **Abra a tela de escolha de habilidade ou equipamento** (tela de três opções ao subir de nível).
2. Clique em **Relocalizar** no auxiliar e aguarde a barra ficar verde.
3. Volte às caixas e **clique em Aplicar novamente**.

Relocalizar na tela de escolha faz o auxiliar travar na estrutura ativa, evitando restos antigos (sintoma: PID/base aponta para um personagem descartado, a leitura confere mas o jogo não muda).

> Também é recomendado relocalizar antes de gravar após trocar de classe, reiniciar o jogo ou começar uma nova partida.

---

## Solução de Problemas

| Sintoma | Solução |
| --- | --- |
| "Jogo não está rodando" / "Jogo fechado" | Inicie o jogo e entre em uma partida |
| Preso em "Localizando…" | A primeira varredura leva alguns segundos; se demorar demais, clique em *Relocalizar* |
| "Falha ao abrir o processo (permissão?)" | Execute o auxiliar como Administrador |
| Gravação diz sucesso mas o jogo não muda | Veja *Se a Gravação Não Funcionar*: relocalize na tela de escolha e grave de novo |
| Interface travada | Feche e reabra o auxiliar |

Arquivo de log: `gui.log` na mesma pasta do executável.  
O idioma escolhido é salvo em `lang.txt` na mesma pasta.

---

## Notas Técnicas (manutenção)

Offsets relativos à base da estrutura do personagem (medidos na v0.148.0):

| Campo | Offset | Observação |
| --- | --- | --- |
| Nível | `0x4D8` | usado na validação |
| Ouro | `0x4F0` | gravável |
| Rerrolar | `0x5A4` | gravável, compartilhado entre habilidades/equipamentos |
| Banir | `0x14F4` | gravável. **`0xBE0` é um campo derivado "valor exibido + 1" — gravá-lo não tem efeito** |

- A estrutura é localizada por assinatura AOB (`1.0, 0.0, 1.0, 1.0, [36 bytes], -1.0`).
- Podem existir vários candidatos válidos; escolhe-se o **maior endereço** (o personagem ativo fica na região alta do heap; restos antigos ficam mais baixos).
- O offset de Banir foi confirmado por teste diferencial: gravar 8 e clicar Banir uma vez muda para 7.
- Código: `Program.cs` (WinForms) + `I18n.cs` (tabela de idiomas), projeto `AzerothPocket.csproj` (`net48`).

Compilar (Windows, .NET SDK):

```bash
dotnet build AzerothPocket.csproj -c Release
```

Saída: `bin\Release\net48\AzerothPocket.exe` (executável único).

---

## Créditos

Baseado no trainer original de **Ffive55**:  
[github.com/Ffive55/azeroth-survivors-trainer](https://github.com/Ffive55/azeroth-survivors-trainer) (jogo 0.119.0 / build 77b20bb3).

AzerothPocket é uma reescrita leve para o jogo **0.148.0**, mantendo apenas os três campos de recursos; offsets e lógica de localização foram medidos novamente. Obrigado a Ffive55 pelo trabalho open-source.

---

## Aviso Legal

Apenas para aprendizado pessoal e uso **local em modo solo**. **Não suporta modo cooperativo.** Não use para prejudicar a justiça de jogos online nem violar termos de serviço.
