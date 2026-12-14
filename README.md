# Crimson Eye

Windows için canlı masaüstü duvar kâğıdı: ASCII karakterlerle çizilen gerçekçi bir göz. Doğrudan Direct3D 11 ile çalışır, masaüstüne (Progman/WorkerW) yerleşir ve arka planda düşük kaynakla döner.

## Ne yapar

- Göz, fare imlecine doğal sıçrayışlarla (saccade) bakar. Boştayken etrafı süzer, ara sıra tedirgin kaçamak bakışlar atar ve nadiren ekranın ortasına ani, keskin bir bakış kilitler.
- Çalan müziğe ve günün saatine göre ruh hâli değişir; şarkı adı göz bebeğinde döner.
- Bildirim gelince o yöne bakar.
- Ekran ışığına göre göz bebeği ve korneadaki yansıma tepki verir. Monitör parlaklığı en düşükteyken göz kapanır, kapak altında bakış hareketi sürer.
- Masaüstüne tıklayınca evre değişir. Yedi evre: Crimson Eye, Uyanış, Gözcü, Kızıl Mühür, Crimson Eclipse, Ejder, Kara Delik.
- Ekran koruyucu olarak da açılabilir.

Davranışların her biri ayarlardan tek tek açılıp kapatılabilir.

## Derleme

.NET Framework 4.x ve bir Windows SDK (fxc, csc) gerekir.

    powershell -ExecutionPolicy Bypass -File build.ps1

## Test

    powershell -ExecutionPolicy Bypass -File Test\test.ps1

`-Goruntu` yalnızca örnek görüntüleri üretir.

## Komutlar

`--background` arka planda başlat, `--pause` / `--resume` duraklat/sürdür, `--saver` ekran koruyucu, `--state` durumu yaz, `--quit` çık.

## Kod

- `eye.hlsl`: üç geçişli shader. Gözü hücre altı çözünürlükte boyar, ASCII hücrelere çevirir, karakterleri atlastan çizer.
- `EyeState.cs`: davranış. Bakış, kırpma, uyku, göz bebeği, evre geçişleri, müziğe ve ışığa tepki.
- `EyeView.cs`, `D3D.cs`, `ShaderCompiler.cs`, `GlyphSet.cs`: Direct3D 11 render ve karakter atlası.
- `WallpaperHost.cs`, `WallpaperWindow.cs`: masaüstüne yerleşme, tepsi menüsü, ömür döngüsü.
- `AudioReactive.cs`, `NowPlaying.cs`, `MediaArtwork.cs`: ses analizi ve çalan parça bilgisi.
- `Native.cs`: Win32 ve WinRT köprüleri.
