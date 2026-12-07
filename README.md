# CrustaIA: identificação de crustáceos por imagem (C# / .NET 8)

Protótipo para o plano de trabalho "Inteligência artificial para identificação de crustáceos da Região Norte".
O **aplicativo Android funciona 100% offline**: a rede neural roda dentro do celular, sem internet e sem servidor.

```
CrustaIA/
├── modelo-base/           MobileNetV2 (ONNX, 8,8 MB): a CNN pré-treinada, igual em todos os projetos
├── src/CrustaIA.Core      Código comum: leitura da foto, CNN, classificador, métricas
├── src/CrustaIA.Trainer   Treina o modelo com as SUAS fotos e gera os relatórios
├── src/CrustaIA.App       Aplicativo Android (.NET MAUI), offline
└── src/CrustaIA.Web       (opcional) Página web + API para usar no computador
```

## Como funciona

```
foto ──▶ MobileNetV2 (CNN pré-treinada) ──▶ 1280 características ──▶ camada final (suas espécies) ──▶ espécie + confiança
         modelo-base/*.onnx                                            modelo/classificador.json
```

1. **Transfer learning:** a MobileNetV2, já treinada com 1,2 milhão de imagens do ImageNet, transforma cada foto em 1280 números que descrevem formas, texturas e cores. Só a **camada final** é treinada com as suas espécies (regressão softmax com regularização L2, otimizador Adam e early stopping). Por isso bastam dezenas ou centenas de fotos por espécie.
2. **Mesmo código em todo lugar:** treinador, app e web usam a mesma rotina de leitura da foto (rotação EXIF, recorte central, 224×224, normalização ImageNet) e o mesmo modelo. O que o treinador mede é o que o app entrega.
3. **Divisão estratificada:** 70% treino, 15% validação e 15% teste, por espécie, com semente fixa.
4. **Data augmentation (só treino):** recorte, espelhamento, rotação ±15°, brilho e contraste. Também **equilibra as espécies** que têm menos fotos.
5. **Avaliação no teste:** acurácia, precisão, recall (= sensibilidade), F1 por espécie e médias macro, e matriz de confusão.

O modelo final da sua pesquisa são dois arquivos: `mobilenetv2-features.onnx` (fixo) e `classificador.json` (gerado pelo treino, com cerca de 25 KB por espécie).

## Requisitos

- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0). Windows, Linux ou macOS (inclusive Mac com chip Apple).
- Para o app: **Visual Studio 2022** com a carga de trabalho **".NET Multi-platform App UI development"** (ou `dotnet workload install maui-android`) e um celular Android 6.0+.
- Não precisa de GPU. O treino roda em CPU em poucos minutos.

## 1. Organize as fotos

Crie a pasta `dados/` na raiz do projeto, com uma subpasta por espécie. O nome da pasta é o nome exibido (`_` vira espaço):

```
CrustaIA/dados/
├── Ucides_cordatus/            foto001.jpg, foto002.jpg, ...
├── Macrobrachium_amazonicum/   ...
└── Callinectes_bocourti/       ...
```

- Mínimo de **5 fotos por espécie**; para resultados confiáveis, procure ter **50 a 100 ou mais**.
- Aceita JPG, PNG, WebP, BMP e TIFF. Arquivos corrompidos são pulados com aviso.
- **Padronize a captura:** mesmo fundo, mesma vista (dorsal/ventral), escala e boa iluminação. Fotografe o animal **centralizado**, porque o modelo recorta o centro da imagem.

## 2. Treine o modelo

Na pasta `CrustaIA/`:

```bash
dotnet run --project src/CrustaIA.Trainer -c Release
```

No Visual Studio: defina `CrustaIA.Trainer` como projeto de inicialização e aperte F5. Ele encontra `dados/` sozinho.

| Opção | Padrão | Para quê |
|---|---|---|
| `--dados` | `dados/` | Pasta das fotos |
| `--saida` | `modelo/` | Onde salvar o modelo e os relatórios |
| `--aumento` | 3 | Variações por foto de treino (`0` desliga) |
| `--sem-balancear` | | Não equilibra espécies com poucas fotos |
| `--limiar` | 0.6 | Confiança abaixo da qual o app avisa para confirmar com especialista |
| `--semente` | 42 | Mude para repetir o experimento com outra divisão |
| `--l2`, `--epocas` | 0.001, 300 | Regularização e limite de épocas |

Arquivos gerados em `modelo/`:

| Arquivo | Conteúdo |
|---|---|
| `classificador.json` | **O modelo das suas espécies** (vai para o app) |
| `relatorio.txt` | Métricas por espécie + matriz de confusão (pronto para a dissertação) |
| `metricas.json` | As mesmas métricas em formato de dados |
| `erros_teste.csv` | Fotos de teste que o modelo errou, para revisão por especialista |
| `divisao.csv` | Em qual conjunto (treino/validação/teste) caiu cada foto |

## 3. Aplicativo Android (offline)

### Instalar no celular

1. Treine o modelo (passo 2). O `modelo/classificador.json` é **incluído automaticamente** no app ao compilar.
2. No celular, ative o **modo desenvolvedor** e a **depuração USB**, e conecte no computador.
3. No Visual Studio, abra `CrustaIA.sln`, escolha `CrustaIA.App` como projeto de inicialização, selecione o celular e aperte F5.

Ou pela linha de comando:
```bash
dotnet build src/CrustaIA.App -f net8.0-android -t:Run
```

### Gerar o APK para instalar em qualquer celular

```bash
dotnet publish src/CrustaIA.App -f net8.0-android -c Release
```

O `.apk` fica em `src/CrustaIA.App/bin/Release/net8.0-android/publish/` (o arquivo que termina em `-Signed.apk`). Envie por WhatsApp, Drive ou cabo e instale, permitindo "instalar apps desconhecidos". **Depois de instalado, não precisa de internet.**

### Usar

- **Tirar foto** ou **Galeria** → **Identificar espécie**. Aparecem a espécie, a confiança e as 3 mais prováveis, com um aviso quando a confiança é baixa.
- A seção **Modelo** mostra as espécies, a data do treino e a acurácia no teste.
- **Atualizar o modelo sem reinstalar:** treine de novo, mande o `classificador.json` para o celular e toque em **Importar modelo**. Para voltar ao original, use **Voltar ao modelo que veio no app**.

## 4. (Opcional) Página web no computador

```bash
dotnet run --project src/CrustaIA.Web -c Release
```

Abra o endereço mostrado no terminal (ex.: `http://localhost:5000`). Ela usa os mesmos `modelo-base/` e `modelo/`.

API: `GET /api/status` e `POST /api/identificar` (multipart, campo `foto`):

```bash
curl -F "foto=@caranguejo.jpg" http://localhost:5000/api/identificar
```

## Para a metodologia da dissertação

- **Arquitetura:** MobileNetV2 pré-treinada no ImageNet (ONNX Model Zoo, `mobilenetv2-12`, camada de classificação removida) como extratora de características (1280 dimensões), seguida de um classificador softmax treinado com as espécies-alvo.
- **Pré-processamento:** correção de orientação EXIF, redimensionamento com recorte central para 224×224 px (interpolação bilinear) e normalização pela média e desvio do ImageNet.
- **Treino:** padronização z-score das características, Adam (taxa 0,001, lotes de 32), regularização L2 = 0,001, early stopping pela perda na validação (paciência de 25 épocas).
- **Inferência embarcada:** ONNX Runtime no próprio dispositivo Android, sem conexão.
- Para reprodutibilidade, registre a semente, o `divisao.csv` e o `relatorio.txt` de cada experimento.

## Limitações importantes

- O modelo **só conhece as espécies em que foi treinado**. Uma espécie nova recebe o nome da mais parecida, e é por isso que existe o aviso de baixa confiança.
- Métricas medidas com poucas fotos de teste variam muito. Informe o número de imagens por espécie ao relatar resultados.
- Fotos do mesmo indivíduo em treino e teste inflam a acurácia. A divisão é feita por foto, não por indivíduo: se tiver várias fotos de um mesmo espécime, prefira usar só uma ou duas por indivíduo.
- Só a camada final é treinada. Com muitas fotos (milhares), ajustar a rede inteira (*fine-tuning*) pode render mais acurácia. É um bom próximo passo.

## Créditos

MobileNetV2: Sandler et al., 2018, *MobileNetV2: Inverted Residuals and Linear Bottlenecks*. Pesos do [ONNX Model Zoo](https://github.com/onnx/models).
