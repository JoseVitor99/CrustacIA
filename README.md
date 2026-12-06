# CrustaIA: identificação de crustáceos por imagem com CNN (C# / .NET 8)

Protótipo para o plano de trabalho "Inteligência artificial para identificação de crustáceos da Região Norte".

```
CrustaIA/
├── src/CrustaIA.Core      Código comum: leitura do dataset, divisão, métricas, padronização de imagem
├── src/CrustaIA.Trainer   Treina a CNN (transfer learning com ML.NET) e gera os relatórios
├── src/CrustaIA.Web       API + página web (ASP.NET Core): foto → espécie + confiança
└── src/CrustaIA.App       Aplicativo Android (.NET MAUI) que usa a câmera e consulta a API
```

```
 [Celular: CrustaIA.App]  ──foto──▶  [Computador: CrustaIA.Web + CNN]  ──▶  espécie + confiança
```

## Como funciona

1. **Transfer learning:** usa uma CNN já treinada em milhões de imagens (ResNet-50 por padrão) e treina apenas a camada final com as espécies de crustáceos. Por isso bastam centenas de fotos, e não milhões.
2. **Padronização:** toda foto, no treino e no app, passa pelo mesmo tratamento: rotação do celular corrigida, lado maior com até 1024 px e formato JPEG.
3. **Divisão estratificada:** 70% treino, 15% validação e 15% teste, mantendo a proporção de cada espécie e usando uma semente fixa (reprodutível).
4. **Data augmentation (só no treino):** espelhamento, rotação de ±15°, recorte, brilho e contraste. Por padrão também **equilibra as espécies**: as que têm menos fotos recebem mais variações.
5. **Avaliação no teste:** acurácia, precisão, recall (= sensibilidade), F1-score por espécie e médias macro, e matriz de confusão. São as métricas do plano de trabalho.

## Requisitos

- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- **Windows ou Linux x64.** O TensorFlow usado pelo ML.NET não roda nativamente em Mac com chip Apple (M1/M2/M3).
- Internet na primeira execução do treino, para o download do modelo pré-treinado (~100 MB).
- GPU é opcional. Em CPU, o treino com algumas centenas de fotos leva de minutos a cerca de 1 hora.

## 1. Organize as fotos

Crie uma subpasta por espécie. O nome da pasta é o nome que o app vai mostrar (`_` vira espaço):

```
dados/
├── Ucides_cordatus/            foto001.jpg, foto002.jpg, ...
├── Macrobrachium_amazonicum/   ...
└── Callinectes_bocourti/       ...
```

- Mínimo de **5 fotos por espécie** (espécies com menos são ignoradas, com aviso). Para resultados confiáveis, procure ter **100 ou mais**.
- São aceitos JPG, PNG, WebP, BMP e TIFF. Arquivos corrompidos são pulados com aviso.
- **Padronize a captura:** mesmo fundo, mesma vista (dorsal/ventral), escala e boa iluminação. Isso pesa mais que a quantidade.
- Pastas que começam com `_` são ignoradas.

## 2. Treine o modelo

Na pasta `CrustaIA/`:

```bash
dotnet run --project src/CrustaIA.Trainer -c Release -- --dados dados
```

Opções úteis:

| Opção | Padrão | Para quê |
|---|---|---|
| `--arquitetura` | `resnet50` | `mobilenet` é mais rápida/leve; `resnet101` e `inception` são alternativas para comparar |
| `--epocas` | 100 | Máximo de épocas; o treino para sozinho quando a validação estabiliza |
| `--aumento` | 3 | Variações por foto de treino (`0` desliga) |
| `--sem-balancear` | | Não equilibra espécies com poucas fotos |
| `--semente` | 42 | Mude para repetir o experimento com outra divisão |
| `--saida` | `modelo` | Pasta de saída |

Arquivos gerados em `modelo/`:

| Arquivo | Conteúdo |
|---|---|
| `modelo.zip` | A CNN treinada (é o que o app carrega) |
| `rotulos.json` | Lista de espécies, na ordem das probabilidades |
| `relatorio.txt` | Métricas por espécie + matriz de confusão (pronto para a dissertação) |
| `metricas.json` | As mesmas métricas em formato de dados |
| `erros_teste.csv` | Fotos de teste que o modelo errou, para revisão por especialista |
| `divisao.csv` | Em qual conjunto (treino/validação/teste) caiu cada foto |

> **Dica para a dissertação:** rode com `--arquitetura resnet50` e `--arquitetura mobilenet` (com `--saida` diferente) e compare os `relatorio.txt`.

## 3. Rode a API e a página web

```bash
dotnet run --project src/CrustaIA.Web -c Release
```

Abra o endereço que aparecer no terminal (ex.: `http://localhost:5000`).

**Para usar a câmera do celular**, conecte o celular na mesma rede Wi-Fi e rode:

```bash
dotnet run --project src/CrustaIA.Web -c Release --urls http://0.0.0.0:5000
```

Depois acesse `http://IP-DO-COMPUTADOR:5000` no celular. No Windows, libere a porta no firewall se pedir.

Configurações em `src/CrustaIA.Web/appsettings.json`:

- `Modelo:Pasta`: onde está o `modelo.zip` (padrão: `../../modelo`)
- `Modelo:LimiarConfianca`: abaixo desse valor (padrão 0,6) o app avisa para confirmar com especialista

### API

| Método | Rota | Descrição |
|---|---|---|
| `GET` | `/api/status` | Se o modelo está carregado e a lista de espécies |
| `POST` | `/api/identificar` | `multipart/form-data` com o campo `foto`. Retorna a espécie, a confiança e as 3 mais prováveis |

```bash
curl -F "foto=@caranguejo.jpg" http://localhost:5000/api/identificar
```

```json
{
  "especie": "Ucides_cordatus",
  "confianca": 0.93,
  "confiancaSuficiente": true,
  "candidatos": [
    { "especie": "Ucides_cordatus", "confianca": 0.93 },
    { "especie": "Callinectes_bocourti", "confianca": 0.05 },
    { "especie": "Macrobrachium_amazonicum", "confianca": 0.02 }
  ]
}
```

## 4. Aplicativo Android (CrustaIA.App)

O app tira a foto com a câmera (ou pega da galeria), envia para o CrustaIA.Web e mostra a espécie, a confiança e as 3 mais prováveis. A CNN roda no computador, não no celular.

### Pré-requisitos

- **Visual Studio 2022** (Windows) com a carga de trabalho **".NET Multi-platform App UI development"**, ou, pela linha de comando: `dotnet workload install maui-android`
- Um celular Android 6.0+ (ou o emulador do Visual Studio)

### Rodar

1. Deixe a API acessível na rede (no computador):
   ```bash
   dotnet run --project src/CrustaIA.Web -c Release --urls http://0.0.0.0:5000
   ```
   Descubra o IP do computador (`ipconfig` no Windows) e libere a porta 5000 no firewall se pedir.
2. **No Visual Studio:** abra `CrustaIA.sln`, escolha `CrustaIA.App` como projeto de inicialização e selecione o celular (com depuração USB ativada) ou o emulador. Depois aperte F5.
   **Ou pela linha de comando**, com o celular conectado via USB:
   ```bash
   dotnet build src/CrustaIA.App -f net8.0-android -t:Run
   ```
3. No app, no campo **Servidor**, digite `IP-DO-COMPUTADOR:5000` (ex.: `192.168.0.15:5000`) e toque em **Salvar e testar conexão**. No emulador, use `10.0.2.2:5000`.

### Gerar o APK para instalar em outros celulares

```bash
dotnet publish src/CrustaIA.App -f net8.0-android -c Release
```

O `.apk` assinado fica em `src/CrustaIA.App/bin/Release/net8.0-android/publish/`. Envie para o celular e instale, permitindo "fontes desconhecidas".

> O app usa `http://` na rede local (sem HTTPS), o que é adequado para laboratório e campo com roteador próprio. Para publicar na internet, coloque a API atrás de HTTPS.

## Limitações importantes

- O modelo **só conhece as espécies em que foi treinado**. Uma espécie nova vai receber o nome da mais parecida, e é por isso que existe o aviso de baixa confiança.
- Métricas medidas com poucas fotos de teste variam muito. Ao relatar resultados, informe o número de imagens por espécie.
- O app precisa de conexão com o computador que roda a API (Wi-Fi local ou roteador levado a campo).
- Fotos da mesma coleta ou do mesmo indivíduo em treino e teste inflam a acurácia. Se tiver várias fotos de um mesmo espécime, o ideal é mantê-las no mesmo conjunto.
