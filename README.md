# TodoAnalyzer

C# projelerindeki **TODO/FIXME** yorumlarını yerel olarak çalışan iki büyük dil modeliyle (LLM) sınıflandıran ve modeller arasındaki uyumu ölçen araç.

Bu depo, *"C# Projelerindeki TODO/FIXME Etiketlerinin Büyük Dil Modelleri Kullanılarak Kritiklik Seviyelerinin Tespiti ve Analizi"* başlıklı dönem projesinin uygulama kısmıdır.

## Ne yapar?

1. **Veri toplama:** GitHub'dan ölçütlere uyan C# projelerini bulur, indirir ve kaynak kodlarındaki TODO/FIXME yorumlarını çıkarır.
2. **Değerlendirme:** Her yorumu iki modele ayrı ayrı gönderir. Modeller her yoruma bir **kategori** ve bir **öncelik** atar.
3. **Kaynak ölçümü:** Değerlendirme sürerken GPU belleği, GPU kullanımı ve RAM tüketimini 2 saniyede bir kaydeder.
4. **Analiz:** İki modelin kararları arasındaki uyumu Cohen's kappa ile hesaplar.

| | |
|---|---|
| Modeller | `qwen2.5-coder:7b` (kod odaklı), `llama3.1:8b` (genel amaçlı) |
| Kategoriler | Security, Bug, Data Integrity, Performance, Maintainability, Feature |
| Öncelikler | Low < Medium < High < Critical |
| Model ayarları | temperature = 0, seed = 42, JSON şemalı yapılandırılmış çıktı |

## Mimari

```
                 POST /api/.../start
  Kullanıcı ───────────────────────────►  TodoAnalyzer.Api  (http://localhost:5094)
                                              │  iş kaydı oluşturur (SQLite)
                                              │  kuyruğa tek mesaj bırakır
                                              ▼
                                         RabbitMQ  (collection-jobs / evaluation-jobs)
                                              │
                                              ▼
                                       TodoAnalyzer.Worker
                     ┌────────────────────────┼─────────────────────────┐
                     ▼                        ▼                         ▼
           CollectionJobConsumer     EvaluationJobConsumer        ResourceSampler
           GitHub → klonla → tara    Ollama'ya sırayla gönder     2 sn'de bir GPU/RAM
                     │                        │                         │
                     ▼                        ▼                         ▼
           ThesisData/Project_XX/     llm_evaluations.db          llm_evaluations.db
           (JSON dosyaları)           (LlmEvaluations)            (ResourceSamples)
```

| Proje | Görevi |
|---|---|
| **TodoAnalyzer.Core** | Ortak kod: GitHub erişimi, kod tarayıcı, Ollama istemcisi, istem (prompt), SQLite kayıtları, RabbitMQ mesajları |
| **TodoAnalyzer.Api** | İşleri başlatan ve durumlarını gösteren REST API (Swagger ile) |
| **TodoAnalyzer.Worker** | Kuyruktaki işleri çalıştıran arka plan servisi |
| **Analysis/** | Kappa analizini yapan tek dosyalık betik |

**Neden kuyruk?** Toplama ve değerlendirme saatler sürer. Api işi kuyruğa bırakıp hemen cevap verir; işi Worker yapar. Worker kapanırsa mesaj kaybolmaz. İş yeniden başladığında tamamlanmış kayıtlar atlanır, kaldığı yerden devam edilir.

**Neden modeller sırayla çalışıyor?** Önce bütün yorumlar birinci modelle, sonra ikinci modelle değerlendirilir. Böylece GPU belleğinde aynı anda tek model bulunur ve kaynak ölçümleri karışmaz.

## Gereksinimler

- .NET 10 SDK
- Docker (RabbitMQ için)
- [Ollama](https://ollama.com) ve iki model:
  ```
  ollama pull qwen2.5-coder:7b
  ollama pull llama3.1:latest
  ```
- `git` (projeleri klonlamak için)
- NVIDIA ekran kartı ve `nvidia-smi` (GPU ölçümü için; yoksa GPU alanları boş kalır)
- İsteğe bağlı: GitHub kişisel erişim token'ı. Token olmadan arama limiti dakikada 10 istek, token ile 30.

## Kurulum ve çalıştırma

**1. RabbitMQ'yu başlat** (bir kez kurulur, sonra Docker ile kendiliğinden açılır):
```
docker run -d --name rabbitmq --restart unless-stopped -p 5672:5672 -p 15672:15672 rabbitmq:4-management
```
Yönetim paneli: http://localhost:15672 (guest / guest)

**2. Ollama'yı başlat:**
```
ollama serve
```

**3. (İsteğe bağlı) GitHub token'ını gizli ayar olarak kaydet** (token koda veya appsettings'e yazılmaz):
```
dotnet user-secrets set "GitHub:Token" "<token>" --project TodoAnalyzer.Worker
```

**4. Derle:**
```
dotnet build TodoAnalyzer.slnx
```

**5. Api'yi ve Worker'ı ayrı terminallerde başlat:**
```
dotnet run --project TodoAnalyzer.Api --launch-profile http
dotnet run --project TodoAnalyzer.Worker
```
Swagger arayüzü: http://localhost:5094/swagger

## Kullanım

### Veri toplama
```
POST /api/Collection/start        → işi başlatır, 202 ve iş kimliği döner
GET  /api/Collection/jobs/{id}    → ilerleme
```
- GitHub'da `language:C# size:100..10000 stars:>=5 fork:false` koşulunu sağlayan projeler yıldız sayısına göre azalan sırada aranır.
- GitHub bir aramada en fazla 1000 sonuç döndürdüğü için arama yıldız aralıklarına bölünür (`>=10000`, `5000..9999`, … `5..19`).
- Her proje klonlanır ve `.cs` dosyaları taranır. **En az 10 TODO/FIXME** içeren projeler kabul edilir.
- Hedef 200 projeye ulaşılınca toplama durur. Daha önce kabul edilen ya da reddedilen projeler yeniden incelenmez.

**Tarama nasıl yapılır?** Yorumlar Roslyn ile bulunur. Yalnızca gerçek yorumlara bakılır, metin içindeki "TODO" kelimeleri sayılmaz. `\b(TODO|FIXME)\b` ifadesiyle eşleşen her satır bir kayıt olur ve kaydedilir: dosya, satır, yorum metni ve yorumun 3 satır öncesi ile 3 satır sonrasındaki kod.

### Değerlendirme
```
POST /api/Evaluation/start        → bütün yorumları iki modelle değerlendirir
GET  /api/Evaluation/jobs/{id}    → ilerleme (processed / total, başarısız sayısı, şu anki model)
POST /api/Evaluation/trial        → kuyruksuz kısa deneme (her modelle birkaç kayıt)
```
- Sonuçlar `(ProjectFolder, ItemId, Model, PromptVersion)` anahtarıyla saklanır. Farklı istem sürümlerinin (v1, v2) sonuçları birbirini ezmez.
- Modele gönderilen isteğin tam metni `RequestJson` sütununda saklanır.

### Diğer uç noktalar
```
GET  /api/Dataset/status           → veri setinin durumu
GET  /api/Dataset/projects         → kabul edilen projeler
GET  /api/Repositories?starsRange=…&page=…   → GitHub araması (deneme)
```

### Demo: tek bir projeyi canlı analiz etme
```
POST /api/Demo/analyze            → verilen GitHub projesini indirir, ilk birkaç yorumu iki modelle değerlendirir
```
Yalnızca Api ve Ollama'nın açık olması yeterlidir; RabbitMQ ve Worker gerekmez. Swagger'da şu istek gönderilir:
```json
{ "repositoryUrl": "https://github.com/ardalis/CleanArchitecture", "maxItems": 5 }
```
- `repositoryUrl`: `https://github.com/sahip/proje` biçiminde herkese açık bir C# projesi.
- `maxItems`: Değerlendirilecek en fazla yorum sayısı (1–20, varsayılan 5).
- Cevapta her yorum için iki modelin kategori, öncelik ve gerekçesi ile iki modelin aynı kararı verip vermediği yer alır.
- Tezdeki istem (v2) ve model ayarları aynen kullanılır. Aynı istek aynı sonucu verir.
- Demo **tez verisine yazmaz**. Proje geçici klasöre indirilir ve iş bitince silinir. Sonuç veritabanına kaydedilmez.

### Analiz
```
dotnet run Analysis/kappa.cs -- TodoAnalyzer.Api/ThesisData/llm_evaluations.db > Analysis/sonuclar_v2.txt
```
Betik veritabanını **salt okunur** açar ve şunları hesaplar:
- **Kategori:** Cohen's kappa
- **Öncelik:** ağırlıksız, doğrusal ve karesel ağırlıklı kappa
- **Her kappa için:** %95 bootstrap güven aralığı (2000 tekrar, seed 42), κmax ve PABAK
- **Alt gruplar:** boş yorumlar hariç, yalnızca boş yorumlar, yalnızca TODO
- **Kategori bazında:** her kategori için evet/hayır uyumu
- **Proje bazında:** her proje için kappa

## Veri dosyaları (`TodoAnalyzer.Api/ThesisData/`)

| Dosya | İçerik | Git'te |
|---|---|---|
| `dataset_manifest.json` | Kabul edilen projeler (URL, commit SHA) ve reddedilenler (neden) | ✓ |
| `Project_XX/analysis.json` | Proje bilgileri: yıldız, boyut, dosya sayısı, TODO/FIXME sayısı | ✓ |
| `Project_XX/todo_items.json` | Projedeki her yorum ve kod bağlamı | ✓ |
| `Project_XX/Source/` | Klonlanan kaynak kod | ✗ (URL + SHA ile yeniden indirilebilir) |
| `llm_evaluations.db` | Model sonuçları (`LlmEvaluations`), kaynak ölçümleri (`ResourceSamples`) | ✗ |
| `collection_jobs.db` | Toplama ve değerlendirme işlerinin durumu | ✗ |

Tezde kullanılan sonuçlar (istem v2) CSV olarak `Analysis/` klasöründedir:

| Dosya | İçerik |
|---|---|
| [`Analysis/llm_evaluations_v2.csv`](Analysis/llm_evaluations_v2.csv) | 18.182 satır: her yorum için her modelin kararı. Proje, dosya, satır, yorum metni, model ve özeti (digest), kategori, öncelik, gerekçe, süre ve token sayıları. Kod bağlamı `ThesisData/Project_XX/todo_items.json` dosyasında, `ProjectFolder` + `ItemId` ile eşleşir. |
| [`Analysis/resource_samples_v2.csv`](Analysis/resource_samples_v2.csv) | 10.065 satır: değerlendirme sürerken 2 saniyede bir alınan GPU belleği, GPU kullanımı, model VRAM'i ve Ollama RAM ölçümleri. `CurrentModel` alanı boş olan ilk satırlar iş başlangıcına aittir. |

CSV dosyaları UTF-8 kodlamalı ve virgülle ayrılmıştır. Sayılarda binlik ayracı kullanılmaz, ondalık ayırıcısı noktadır (ör. `1523.75`).

## Mevcut veri seti

- **Projeler:** 200 C# projesi (Ekim–Aralık 2026). İncelenen 1.225 adaydan kriterleri sağlayanlar alındı.
- **Yorumlar:** 9.091 (8.569 TODO, 522 FIXME).
- **Değerlendirmeler:** 18.182, istem v2 ile. Tamamı başarılı, toplam süre yaklaşık 5 sa 54 dk.
- **Analiz sonuçları:** [Analysis/sonuclar_v2.txt](Analysis/sonuclar_v2.txt)
- **Ham sonuçlar:** [Analysis/llm_evaluations_v2.csv](Analysis/llm_evaluations_v2.csv), [Analysis/resource_samples_v2.csv](Analysis/resource_samples_v2.csv)

## Tekrar üretilebilirlik

- Her projenin incelenen sürümü commit SHA ile kayıtlıdır.
- Modeller temperature = 0 ve seed = 42 ile çalışır. Aynı istek aynı cevabı üretir.
- İstem sürümü (`TodoEvaluationPrompt.Version`) ve model özeti (digest) her sonuçla birlikte saklanır.
- Bootstrap güven aralıkları sabit seed ile hesaplanır.

## Lisans

[MIT](LICENSE). Çalışmada kullanılan GitHub projelerinin kodu ve yorumları kendi sahiplerinin lisanslarına tabidir.
