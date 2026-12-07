type Curve = (x: number) => number;
const functions = new Map<string, Curve>([
  ['sin', Math.sin], ['cos', Math.cos], ['tan', Math.tan],
  ['abs', Math.abs], ['sqrt', Math.sqrt], ['log', Math.log10], ['ln', Math.log],
  ['exp', Math.exp],
]);

// Parse once per expression, not once per pixel. No JavaScript evaluation.
export function compileCurve(input: string): Curve {
  if (input.length > 512) throw Error('Biểu thức quá dài (tối đa 512 ký tự).');
  const source = input.trim().toLowerCase().replace(/^(?:y|f\s*\(\s*x\s*\))\s*=\s*/, '')
    .replace(/²/g, '^2').replace(/³/g, '^3').replace(/π/g, 'pi')
    .replace(/−/g, '-').replace(/[×·]/g, '*').replace(/÷/g, '/').replace(/\*\*/g, '^');
  if (/[=y]/.test(source)) throw Error('Chỉ hỗ trợ hàm y = f(x). Hãy nhập vế phải theo biến x.');
  const tokens = source.match(/\d+(?:\.\d*)?(?:e[+-]?\d+)?|\.\d+|[a-z]+|[^\s]/g) ?? [];
  let i = 0;
  const peek = () => tokens[i] ?? '';
  function group(): Curve {
    const f = sum();
    if (tokens[i++] !== ')') throw Error('Thiếu dấu ngoặc đóng ).');
    return f;
  }
  function atom(): Curve {
    const t = tokens[i++];
    if (!t) throw Error('Biểu thức còn thiếu số, biến x hoặc hàm.');
    if (/^[.\d]/.test(t) && Number.isFinite(Number(t))) return () => Number(t);
    if (t === 'x') return x => x;
    if (t === 'pi' || t === 'e') return () => t === 'pi' ? Math.PI : Math.E;
    if (t === '(') return group();
    if (t === '√') { const f = atom(); return x => Math.sqrt(f(x)); }
    const fn = functions.get(t);
    if (!fn) throw Error('Không hỗ trợ ký hiệu: ' + t);
    if (tokens[i++] !== '(') throw Error('Hãy đặt đối số trong ngoặc, ví dụ sin(x).');
    const f = group();
    return x => fn(f(x));
  }
  function unary(): Curve {
    if (peek() === '-' || peek() === '+') {
      const sign = tokens[i++] === '-' ? -1 : 1, f = unary();
      return x => sign * f(x);
    }
    const a = atom();
    if (peek() !== '^') return a;
    i++; const b = unary(); return x => a(x) ** b(x);
  }
  function product(): Curve {
    let f = unary();
    while (['*', '/', '%'].includes(peek()) || /^[a-z(√]/.test(peek())) {
      const op = ['*', '/', '%'].includes(peek()) ? tokens[i++] : '*';
      const a = f, b = unary();
      f = x => op === '/' ? a(x)/b(x) : op === '%' ? a(x)%b(x) : a(x)*b(x);
    }
    return f;
  }
  function sum(): Curve {
    let f = product();
    while (peek() === '+' || peek() === '-') {
      const op = tokens[i++], a = f, b = product();
      f = x => op === '+' ? a(x)+b(x) : a(x)-b(x);
    }
    return f;
  }
  const f = sum();
  if (i !== tokens.length) throw Error('Ký hiệu không đúng vị trí: ' + peek());
  return f;
}

// Sample in real coordinates. Only join steep intervals if the midpoint
// follows the chord; opposite branches near a pole fail this check.
export function plotCurve(f: Curve, xmin: number, xmax: number, ymin: number, ymax: number,
  samples: number, segment: (x0: number, y0: number, x1: number, y1: number) => void) {
  let x0 = xmin, y0 = f(x0), hasReal = Number.isFinite(y0), visible = false;
  const span = ymax-ymin;
  for (let i=1; i<=samples; i++) {
    const x = xmin + (xmax-xmin)*i/samples, y = f(x);
    hasReal ||= Number.isFinite(y);
    if (Number.isFinite(y0) && Number.isFinite(y) && Math.min(y0,y)<=ymax && Math.max(y0,y)>=ymin) {
      if (Math.abs(y-y0)<span/32 || Math.abs(f((x+x0)/2)-(y+y0)/2)<span/64) {
        segment(x0,y0,x,y); visible = true;
      }
    }
    x0=x; y0=y;
  }
  return visible ? '' : hasReal ? 'Không thấy đường cong trong khung hiện tại. Hãy thử thu nhỏ.' :
    'Không tìm thấy giá trị thực hữu hạn tại các điểm lấy mẫu trong khoảng x đang xem.';
}
