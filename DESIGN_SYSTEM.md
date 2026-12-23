# Mekanika tasarım sistemi

Kısa başvuru. Kaynak her zaman koddur: renkler `wwwroot/css/app.css` içindeki `:root`
bloğunda, ikonlar `Shared/ModuleIcon.razor` dosyasında, ikon ve sonuç stilleri
`wwwroot/css/modern-icons.css` dosyasında.

## Renkler

| Değişken | Değer | Kullanım |
|---|---|---|
| `--primary` | `#0077be` | Ana mavi: düğmeler, bağlantılar, PDF bölüm başlıkları |
| `--primary-dark` | `#005a91` | Üzerine gelme durumu, koyu mavi metin |
| `--dark` | `#2b3550` | Kenar çubuğu |
| `--signal` | `#e07a30` | Yalnızca etkin menü satırı ve klavye odağı |
| `--signal-dark` | `#a9531a` | Beyaz zeminde turuncu metin gerekirse |
| `--gray-600` | `#6c757d` | Beyaz zeminde ikincil metin |
| `--gray-600-on-tint` | `#5f666e` | Gri zeminde ikincil metin |

Turuncuyu üçüncü bir yerde kullanmayın; iki işareti bulunabilir kılan şey başka yerde olmamasıdır.

## İkonlar

Sayfaya doğrudan çizilen, tek renkli SVG'lerdir; bulundukları yerin metin rengini alırlar.
İkon yazı tipi veya CDN kullanılmaz.

```razor
<ModuleIcon Type="geometry" Size="medium" Style="solid" />
```

| Parametre | Değerler |
|---|---|
| `Type` | `ModuleIcon.razor` içindeki `Icons` sözlüğünün anahtarları |
| `Size` | `small` 28 px, `medium` 40 px, `large` 56 px, `xlarge` 80 px, `button` 18 px (kutusuz) |
| `Style` | `default`, `transparent`, `solid`, `outline`, `gradient` (mavi) |
| `CustomStyle` | Ek satır içi CSS |

Kart başlığında `medium` ve `solid`, sayfa başlığında `large` ve `transparent`, düğmede `button`
ve `default` kullanılır.

Yeni ikon eklemek için `Icons` sözlüğüne 24 × 24 alana çizilmiş SVG içeriğini yazın. Çizgi
kalınlığı (1,6) ve renk bileşenden gelir.

## Stil dosyaları

Ortak stiller `app.css` ve `modern-icons.css` içindedir. Birini değiştirince `index.html`
içindeki iki `?v=` sayısını birlikte artırın. Sayfa düzeni ve sonuç tabloları için `CLAUDE.md`
dosyasına bakın.
