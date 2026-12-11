"""Kaynak ve çıktının çözülen karelerinin sunum zamanlarını karşılaştırır (bağımsız)."""
import sys
sys.argv, args = sys.argv[:1], sys.argv[1:]
exec(open(__import__("os").path.join(__import__("os").path.dirname(__file__), "cikti.py")).read().split("for yol in sys.argv")[0])
for kaynak, cikti in zip(args[::2], args[1::2]):
    a, b = kareler(kaynak), kareler(cikti)
    a0, b0 = a[0][0], b[0][0]
    fa = [x[0] - a0 for x in a]; fb = [x[0] - b0 for x in b]
    farkli = [(i, float(x), float(y)) for i, (x, y) in enumerate(zip(fa, fb)) if abs(x - y) > Fraction(1, 2000)]
    son_a = a[-1][0] + a[-1][1] - a0; son_b = b[-1][0] + b[-1][1] - b0
    print(f"{cikti.rsplit('/',1)[-1]}: kaynak {len(a)} kare, çıktı {len(b)} kare; ilk pts kaynak {float(a0):.4f} çıktı {float(b0):.4f}; "
          f"zaman farkı olan kare {len(farkli)} {farkli[:3]}; son kare bitişi kaynak {float(son_a):.4f} çıktı {float(son_b):.4f}; "
          f"I/IDR çıktı {[i for i,x in enumerate(b) if x[3]==1]}")
