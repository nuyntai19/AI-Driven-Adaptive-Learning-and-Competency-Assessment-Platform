// Additive local demo bank. No attempts, grades, learning paths or existing questions are changed.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const { mysql, readEnv, sqlString } = require('./mysql_admin.cjs');

const PREFIX = '[DỮ LIỆU DÙNG THỬ · TOÁN V1]';
const GRADES = {
  'MATH-FUNCTIONS': 10, 'MATH10-QUADRATIC': 10, 'MATH10-COORDINATE': 10,
  'MATH-EXP-LOG': 11, 'MATH11-TRIG': 11, 'MATH11-TRIG-EQUATIONS': 11,
  'MATH-ANTIDERIVATIVE': 12, 'MATH12-DERIVATIVE': 12, 'MATH12-OPTIMIZATION': 12,
};
function rational(a, b = 1) {
  assert.ok(Number.isSafeInteger(a) && Number.isSafeInteger(b) && b !== 0);
  if (b < 0) { a = -a; b = -b; }
  const gcd = (x, y) => y ? gcd(y, x % y) : x;
  const d = gcd(Math.abs(a), b);
  return b / d === 1 ? String(a / d) : `${a / d}/${b / d}`;
}
function numeric(answer) {
  const [a, b = 1] = answer.split('/').map(Number); return a / b;
}
function polynomial(a, b, c) {
  return `${a === 1 ? '' : a === -1 ? '-' : a}x^2${b < 0 ? '-' : '+'}${Math.abs(b)}x${c < 0 ? '-' : '+'}${Math.abs(c)}`;
}
function generate(code, offset = 0) {
  assert.ok(GRADES[code]);
  const out = [];
  for (let family = 0; family < 10; family++) for (let n = 1 + offset; n <= 12 + offset; n++) {
    const a = 2 + n % 5, b = n - 7, c = 3 - n, t = n % 7 - 3;
    const add = (text, answer, solution, verify, focus) => {
      answer = String(answer);
      assert.match(answer, /^-?\d+(?:\/\d+)?$/);
      assert.ok(verify(numeric(answer)), `Invalid reference: ${code}/${family}/${n}`);
      out.push({ text: `${PREFIX} ${text} Chỉ nhập giá trị được hỏi ở dòng đáp án cuối.`, answer,
        solution, focus, difficulty: 1 + Math.floor(family / 2), seconds: 60 + Math.floor(family / 2) * 30 });
    };
    const near = (x, y) => Math.abs(x - y) < 1e-7;
    if (code === 'MATH-FUNCTIONS') {
      const cases = [
        () => add(String.raw`Cho $f(x)=${a}x+(${b})$. Tính $f(${t})$.`, a*t+b, `Thay x=${t}: f(${t})=${a}×(${t})+(${b})=${a*t+b}.`, x => x === a*t+b, 'Giá trị hàm số'),
        () => add(String.raw`Cho $f(x)=${a}x+(${b})$. Tìm $x$ để $f(x)=${a*t+b}$.`, t, `Giải ${a}x+(${b})=${a*t+b}, được x=${t}.`, x => a*x+b === a*t+b, 'Hàm số bậc nhất'),
        () => add(String.raw`Đường thẳng qua $A(${n};${b})$, $B(${n+2};${b+2*a})$. Tìm hệ số góc.`, a, `Hệ số góc = [${b+2*a}-(${b})]/[${n+2}-${n}]=${a}.`, x => near(b+x*2,b+2*a), 'Hệ số góc'),
        () => add(String.raw`Đồ thị $y=${a}x+(${b})$ cắt trục tung tại điểm có tung độ bao nhiêu?`, b, `Trên trục tung x=0, suy ra y=${b}.`, x => x === b, 'Giao điểm với trục tọa độ'),
        () => add(String.raw`Cho $f(x)=${polynomial(a,b,c)}$. Tính $f(${t})$.`, a*t*t+b*t+c, `Thay x=${t}, tính ${a}×(${t})²+(${b})×(${t})+(${c})=${a*t*t+b*t+c}.`, x => x === a*t*t+b*t+c, 'Giá trị hàm bậc hai'),
        () => add(String.raw`Tìm hoành độ đỉnh của đồ thị $y=(x-${n})^2+(${c})$.`, n, `Dạng y=(x-h)²+k có đỉnh (h;k). Hoành độ đỉnh bằng ${n}.`, x => (x-n)**2 === 0, 'Đỉnh parabol'),
        () => add(String.raw`Tìm giá trị nhỏ nhất trên $\mathbb{R}$ của $f(x)=(x-${n})^2+(${c})$.`, c, `Vì (x-${n})²≥0, f(x)≥${c}; dấu bằng tại x=${n}.`, x => x === c, 'Cực trị hàm bậc hai'),
        () => add(String.raw`Hàm số $y=1/(x-${n})$ không xác định tại giá trị $x$ nào?`, n, `Mẫu phải khác 0; x-${n}=0 khi x=${n}.`, x => x-n === 0, 'Tập xác định'),
        () => add(String.raw`Tập xác định của $y=\sqrt{x-${n}}$ là $[m;+\infty)$. Tìm $m$.`, n, `Điều kiện x-${n}≥0, tức x≥${n}. Do đó m=${n}.`, x => x-n === 0, 'Tập xác định'),
        () => add(String.raw`Cho $f(x)=${a}x+(${b})$, $g(x)=x^2+(${c})$. Tính $f(g(${t}))$.`, a*(t*t+c)+b, `g(${t})=${t*t+c}; f(g(${t}))=${a}×(${t*t+c})+(${b})=${a*(t*t+c)+b}.`, x => x === a*(t*t+c)+b, 'Hàm hợp'),
      ]; cases[family]();
    } else if (code === 'MATH10-QUADRATIC') {
      const r = -n, s = 2*n+1, B = -(r+s), C = r*s, p = polynomial(1,B,C);
      const cases = [
        () => add(String.raw`Phương trình $${p}=0$ có hai nghiệm. Tính tổng hai nghiệm.`, r+s, `Theo Viète, tổng nghiệm = -b/a=${-B}.`, x => x === -B, 'Định lý Viète'),
        () => add(String.raw`Phương trình $${p}=0$ có hai nghiệm. Tính tích hai nghiệm.`, r*s, `Theo Viète, tích nghiệm = c/a=${C}.`, x => x === C, 'Định lý Viète'),
        () => add(String.raw`Tìm nghiệm lớn hơn của phương trình $${p}=0$.`, s, `Phân tích (x+${n})(x-${s})=0. Nghiệm là ${r}, ${s}; nghiệm lớn hơn là ${s}.`, x => near(x*x+B*x+C,0) && x > r, 'Giải phương trình bậc hai'),
        () => add(String.raw`Tìm nghiệm nhỏ hơn của phương trình $${p}=0$.`, r, `Phân tích (x+${n})(x-${s})=0. Nghiệm nhỏ hơn là ${r}.`, x => near(x*x+B*x+C,0) && x < s, 'Giải phương trình bậc hai'),
        () => add(String.raw`Tính biệt thức $\Delta$ của phương trình $${p}=0$.`, B*B-4*C, `Δ=b²-4ac=(${B})²-4×(${C})=${B*B-4*C}.`, x => x === (s-r)**2, 'Biệt thức delta'),
        () => add(String.raw`Cho $f(x)=${p}$. Tính $f(${n+1})$.`, (n+1)**2+B*(n+1)+C, `Dùng f(x)=(x-${r})(x-${s}), được f(${n+1})=${(n+1-r)*(n+1-s)}.`, x => x === (n+1-r)*(n+1-s), 'Giá trị đa thức'),
        () => add(String.raw`Tìm hoành độ đỉnh của $y=${p}$.`, rational(-B,2), `Hoành độ đỉnh x=-b/(2a)=${rational(-B,2)}.`, x => 2*x+B === 0, 'Đỉnh parabol'),
        () => add(String.raw`Tìm $k$ để phương trình $x^2+${a}x+k=0$ có nghiệm $x=${n}$.`, -n*n-a*n, `Thay x=${n}: ${n*n}+${a*n}+k=0, suy ra k=${-n*n-a*n}.`, x => n*n+a*n+x === 0, 'Phương trình chứa tham số'),
        () => add(String.raw`Tìm $k$ để phương trình $x^2-${2*n}x+k=0$ có nghiệm kép.`, n*n, `Nghiệm kép khi Δ=(${2*n})²-4k=0. Vậy k=${n*n}.`, x => (2*n)**2-4*x === 0, 'Nghiệm kép'),
        () => add(String.raw`Hai nghiệm của $${p}=0$ là $x_1,x_2$. Tính $x_1^2+x_2^2$.`, r*r+s*s, `x₁²+x₂²=(x₁+x₂)²-2x₁x₂=(${r+s})²-2×(${C})=${r*r+s*s}.`, x => x === B*B-2*C, 'Biến đổi biểu thức Viète'),
      ]; cases[family]();
    } else if (code === 'MATH10-COORDINATE') {
      const cases = [
        () => add(String.raw`Cho $A(${n};${b})$, $B(${n+a};${b+2})$. Tìm hoành độ của $\overrightarrow{AB}$.`, a, `Hoành độ AB=xB-xA=${n+a}-${n}=${a}.`, x => n+x === n+a, 'Tọa độ vectơ'),
        () => add(String.raw`Cho $A(${n};${b})$, $B(${n+a};${b+2})$. Tìm tung độ của $\overrightarrow{AB}$.`, 2, `Tung độ AB=yB-yA=${b+2}-(${b})=2.`, x => b+x === b+2, 'Tọa độ vectơ'),
        () => add(String.raw`Cho $\vec{u}=(${n};${a})$, $\vec{v}=(${b};2)$. Tính $\vec{u}\cdot\vec{v}$.`, n*b+2*a, `Tích vô hướng =${n}×(${b})+${a}×2=${n*b+2*a}.`, x => x === n*b+a*2, 'Tích vô hướng'),
        () => add(String.raw`Cho $\vec{u}=(${n};${a})$. Tính bình phương độ dài $|\vec{u}|^2$.`, n*n+a*a, `Bình phương độ dài =${n}²+${a}²=${n*n+a*a}.`, x => near(Math.sqrt(x),Math.hypot(n,a)), 'Độ dài vectơ'),
        () => add(String.raw`Cho $A(${n};${b})$, $B(${n+a};${b+2})$. Tính $AB^2$.`, a*a+4, `AB²=(${n+a}-${n})²+(${b+2}-(${b}))²=${a*a+4}.`, x => near(Math.sqrt(x),Math.hypot(a,2)), 'Khoảng cách'),
        () => add(String.raw`Cho $A(${n};0)$, $B(${n+2*a};4)$. Tìm hoành độ trung điểm $AB$.`, n+a, `xM=(xA+xB)/2=(${n}+${n+2*a})/2=${n+a}.`, x => 2*x === n+n+2*a, 'Trung điểm'),
        () => add(String.raw`Cho $A(0;${n})$, $B(4;${n+2*a})$. Tìm tung độ trung điểm $AB$.`, n+a, `yM=(yA+yB)/2=(${n}+${n+2*a})/2=${n+a}.`, x => 2*x === n+n+2*a, 'Trung điểm'),
        () => add(String.raw`Đường tròn $(x-${n})^2+(y+${a})^2=${(n+2)**2}$. Tìm bán kính.`, n+2, `R²=${(n+2)**2}, bán kính dương R=${n+2}.`, x => x > 0 && x*x === (n+2)**2, 'Phương trình đường tròn'),
        () => add(String.raw`Hai vectơ $(${n};1)$ và $(1;k)$ vuông góc. Tìm $k$.`, -n, `Vuông góc khi tích vô hướng bằng 0: ${n}+k=0, nên k=${-n}.`, x => n+x === 0, 'Vectơ vuông góc'),
        () => add(String.raw`Tam giác có $A(${n};0)$, $B(${n+3};1)$, $C(${n+6};4)$. Tìm hoành độ trọng tâm.`, n+3, `xG=(xA+xB+xC)/3=${3*n+9}/3=${n+3}.`, x => 3*x === n+n+3+n+6, 'Trọng tâm'),
      ]; cases[family]();
    } else if (code === 'MATH-EXP-LOG') {
      const base = 2+n%3, k = 1+n%5, power = base**k;
      const cases = [
        () => add(String.raw`Tính $\log_{${base}}(${power})$.`, k, `Vì ${base}^${k}=${power}, logarit bằng ${k}.`, x => base**x === power, 'Định nghĩa logarit'),
        () => add(String.raw`Giải $${base}^{x+${n}}=${base**(k+n%2)}$.`, k+n%2-n, `Cùng cơ số ${base}>0, khác 1: x+${n}=${k+n%2}, nên x=${k+n%2-n}.`, x => base**(x+n) === base**(k+n%2), 'Phương trình mũ'),
        () => add(String.raw`Giải $\log_{${base}}(x-${n})=${k}$.`, n+power, `Điều kiện x>${n}. x-${n}=${base}^${k}=${power}, nên x=${n+power}.`, x => x>n && near(Math.log(x-n)/Math.log(base),k), 'Phương trình logarit'),
        () => add(String.raw`Tính $${base}^{${n+2}}/${base}^{${n}}$.`, base*base, `Chia lũy thừa cùng cơ số: ${base}^{${n+2}-${n}}=${base}²=${base*base}.`, x => near(x,base**(n+2)/base**n), 'Quy tắc lũy thừa'),
        () => add(String.raw`Viết $(${base}^{${n}})^2=${base}^m$. Tìm $m$.`, 2*n, `Lũy thừa của lũy thừa: m=${n}×2=${2*n}.`, x => near(base**x,(base**n)**2), 'Quy tắc lũy thừa'),
        () => add(String.raw`Tính $\log_{${base}}(${base}^{${n}}\cdot${base}^2)$.`, n+2, `Cộng số mũ trong tích: log cơ số ${base} của ${base}^{${n+2}} bằng ${n+2}.`, x => near(x,Math.log(base**n*base**2)/Math.log(base)), 'Logarit của tích'),
        () => add(String.raw`Tính $\ln(e^{${n}})$.`, n, `ln là logarit cơ số e, nên ln(e^${n})=${n}.`, x => near(x,Math.log(Math.exp(n))), 'Logarit tự nhiên'),
        () => add(String.raw`Giải phương trình $e^{2x-${n}}=1$.`, rational(n,2), `e^u=1 khi u=0. Do đó 2x-${n}=0, x=${rational(n,2)}.`, x => Math.exp(2*x-n) === 1, 'Phương trình mũ'),
        () => add(String.raw`Gửi ${100*n} triệu đồng với lãi kép 10%/năm. Sau 2 năm có bao nhiêu triệu đồng?`, 121*n, `Số tiền =${100*n}×(1+0,1)²=${121*n} triệu đồng.`, x => near(x,100*n*1.1**2), 'Ứng dụng lãi kép'),
        () => add(String.raw`Giải $\log_{${base}}(x+${n})=2$.`, base*base-n, `x+${n}=${base}²=${base*base}, suy ra x=${base*base-n}; thỏa x+${n}>0.`, x => x+n>0 && near(Math.log(x+n)/Math.log(base),2), 'Điều kiện logarit'),
      ]; cases[family]();
    } else if (code === 'MATH11-TRIG') {
      const p=n+1, h=n+3;
      const cases = [
        () => add(String.raw`Tính $${n}(\sin^2 x+\cos^2 x)$ với mọi $x$.`, n, `Dùng sin²x+cos²x=1, kết quả bằng ${n}.`, x => near(x,n*(Math.sin(n)**2+Math.cos(n)**2)), 'Hệ thức lượng giác'),
        () => add(String.raw`Chu kỳ cơ bản của $y=\sin(${n}x)$ là $k\pi$. Tìm $k$.`, rational(2,n), `T=2π/|${n}|, nên k=${rational(2,n)}.`, x => near(x*n,2), 'Chu kỳ'),
        () => add(String.raw`Tính $\cos(${2*n}\pi)$.`, 1, `Góc ${2*n}π là ${n} vòng tròn, cos bằng 1.`, x => near(x,Math.cos(2*n*Math.PI)), 'Giá trị lượng giác'),
        () => add(String.raw`Tính $\sin(\pi/2+${2*n}\pi)$.`, 1, `Tính tuần hoàn: sin(π/2+${2*n}π)=sin(π/2)=1.`, x => near(x,Math.sin(Math.PI/2+2*n*Math.PI)), 'Tính tuần hoàn'),
        () => add(String.raw`Tính $\tan(${n}\pi)$.`, 0, `tan có chu kỳ π; tan(${n}π)=tan0=0.`, x => near(x,Math.tan(n*Math.PI)), 'Giá trị lượng giác'),
        () => add(String.raw`Tính $\cos(${2*n+1}\pi)$.`, -1, `Đây là bội lẻ của π, nên cos bằng -1.`, x => near(x,Math.cos((2*n+1)*Math.PI)), 'Công thức cung liên quan'),
        () => add(String.raw`Biết $\sin x=${p}/${h}$. Tính $\cos^2 x$.`, rational(h*h-p*p,h*h), `cos²x=1-sin²x=1-(${p}/${h})²=${rational(h*h-p*p,h*h)}.`, x => near(x+(p/h)**2,1), 'Hệ thức lượng giác'),
        () => add(String.raw`Biết $\sin x=${p}/${h}$. Tính $\cos(2x)$.`, rational(h*h-2*p*p,h*h), `cos2x=1-2sin²x=${rational(h*h-2*p*p,h*h)}.`, x => near(x,Math.cos(2*Math.asin(p/h))), 'Công thức góc đôi'),
        () => add(String.raw`Tìm giá trị lớn nhất của $y=${a}\sin x+(${b})$.`, a+b, `sinx≤1 và ${a}>0, nên y≤${a}+(${b})=${a+b}; đạt tại x=π/2.`, x => x === a+b, 'Giá trị lớn nhất hàm lượng giác'),
        () => add(String.raw`Tìm giá trị nhỏ nhất của $y=${a}\cos x+(${b})$.`, b-a, `cosx≥-1, nên y≥-${a}+(${b})=${b-a}; đạt tại x=π.`, x => x === b-a, 'Giá trị nhỏ nhất hàm lượng giác'),
      ]; cases[family]();
    } else if (code === 'MATH11-TRIG-EQUATIONS') {
      const cases = [
        () => add(String.raw`Có bao nhiêu nghiệm của $\sin x=0$ trên $[0;${n}\pi]$?`, n+1, `x=kπ, k=0,1,…,${n}; có ${n+1} nghiệm.`, x => x === Array.from({length:n+1},(_,k)=>k).filter(k=>k>=0&&k<=n).length, 'Đếm nghiệm lượng giác'),
        () => add(String.raw`Có bao nhiêu nghiệm của $\cos x=0$ trên $[0;${2*n}\pi)$?`, 2*n, `x=π/2+kπ, k=0,…,${2*n-1}; có ${2*n} nghiệm.`, x => x === Array.from({length:4*n+1},(_,k)=>k-2*n).filter(k=>0<=.5+k&&.5+k<2*n).length, 'Đếm nghiệm lượng giác'),
        () => add(String.raw`Có bao nhiêu nghiệm của $\sin x=1$ trên $[0;${2*n}\pi)$?`, n, `x=π/2+2kπ, k=0,…,${n-1}; có ${n} nghiệm.`, x => x === Array.from({length:2*n+1},(_,k)=>k-n).filter(k=>0<=.5+2*k&&.5+2*k<2*n).length, 'Phương trình sin cơ bản'),
        () => add(String.raw`Có bao nhiêu nghiệm của $\cos x=1$ trên $[0;${2*n}\pi)$?`, n, `x=2kπ, k=0,…,${n-1}; đầu mút phải bị loại.`, x => x === Array.from({length:2*n+1},(_,k)=>k-n).filter(k=>0<=2*k&&2*k<2*n).length, 'Phương trình cos cơ bản'),
        () => add(String.raw`Có bao nhiêu nghiệm của $\tan x=0$ trên $[0;${n}\pi)$?`, n, `x=kπ, k=0,…,${n-1}; có ${n} nghiệm.`, x => x === Array.from({length:2*n+1},(_,k)=>k-n).filter(k=>0<=k&&k<n).length, 'Phương trình tan cơ bản'),
        () => add(String.raw`Có bao nhiêu nghiệm của $\sin(${n}x)=0$ trên $(0;\pi)$?`, n-1, `x=kπ/${n}, với 0<k<${n}; có ${n-1} nghiệm.`, x => x === Array.from({length:n+1},(_,k)=>k).filter(k=>0<k/n&&k/n<1).length, 'Phương trình lượng giác có hệ số'),
        () => add(String.raw`Có bao nhiêu nghiệm của $\cos(${n}x)=0$ trên $(0;\pi)$?`, n, `x=(π/2+kπ)/${n}, k=0,…,${n-1}; có ${n} nghiệm.`, x => x === Array.from({length:2*n+1},(_,k)=>k-n).filter(k=>0<(.5+k)/n&&(.5+k)/n<1).length, 'Phương trình lượng giác có hệ số'),
        () => add(String.raw`Nghiệm dương nhỏ nhất của $\sin(x/${n})=0$ là $k\pi$. Tìm $k$.`, n, `x/${n}=mπ. Nghiệm dương nhỏ nhất ứng với m=1: x=${n}π, k=${n}.`, x => x>0 && near(Math.sin(x*Math.PI/n),0) && x === n, 'Nghiệm dương nhỏ nhất'),
        () => add(String.raw`Có bao nhiêu nghiệm của $\tan(${n}x)=0$ trên $[0;\pi)$?`, n, `x=kπ/${n}, k=0,…,${n-1}; có ${n} nghiệm.`, x => x === Array.from({length:n+1},(_,k)=>k).filter(k=>0<=k/n&&k/n<1).length, 'Phương trình tan có hệ số'),
        () => add(String.raw`Có bao nhiêu nghiệm của $\cos x=-1$ trên $[0;${2*n}\pi)$?`, n, `x=π+2kπ, k=0,…,${n-1}; có ${n} nghiệm.`, x => x === Array.from({length:2*n+1},(_,k)=>k-n).filter(k=>0<=1+2*k&&1+2*k<2*n).length, 'Phương trình cos cơ bản'),
      ]; cases[family]();
    } else if (code === 'MATH-ANTIDERIVATIVE') {
      const p=1+n%4;
      const integral = (f,l,r) => { const steps=2000, dx=(r-l)/steps; let sum=0; for(let i=0;i<steps;i++)sum+=f(l+(i+.5)*dx)*dx; return sum; };
      const approx = (x,y) => Math.abs(x-y)<1e-3;
      const cases = [
        () => add(String.raw`Một nguyên hàm của $f(x)=${n}x^{${p}}$ có dạng $F(x)=kx^{${p+1}}$. Tìm $k$.`, rational(n,p+1), `Quy tắc nguyên hàm lũy thừa: k=${n}/(${p}+1)=${rational(n,p+1)}.`, x => near(x*(p+1)*2**p,n*2**p), 'Nguyên hàm lũy thừa'),
        () => add(String.raw`Biết $F'(x)=${n}x$, $F(0)=${b}$. Tính $F(2)$.`, 2*n+b, `F(x)=(${n}/2)x²+C; F(0)=${b} cho C=${b}. F(2)=${2*n+b}.`, x => approx(x-b,integral(v=>n*v,0,2)), 'Nguyên hàm có điều kiện'),
        () => add(String.raw`Biết $F'(x)=${a}$, $F(0)=${b}$. Tính $F(${n})$.`, a*n+b, `F(x)=${a}x+${b}; thay x=${n}, được ${a*n+b}.`, x => approx(x-b,integral(()=>a,0,n)), 'Nguyên hàm hằng số'),
        () => add(String.raw`Tính $\int_0^{${n}}2x\,dx$.`, n*n, `Nguyên hàm là x². Thay cận: ${n}²-0²=${n*n}.`, x => approx(x,integral(v=>2*v,0,n)), 'Tích phân đa thức'),
        () => add(String.raw`Tính $\int_0^1 ${n}x^2\,dx$.`, rational(n,3), `Nguyên hàm (${n}/3)x³; thay cận 0 và 1, kết quả ${rational(n,3)}.`, x => approx(x,integral(v=>n*v*v,0,1)), 'Tích phân lũy thừa'),
        () => add(String.raw`Tính $\int_0^{${n}}(2x+1)\,dx$.`, n*n+n, `Nguyên hàm x²+x; thay cận được ${n}²+${n}=${n*n+n}.`, x => approx(x,integral(v=>2*v+1,0,n)), 'Tích phân tổng'),
        () => add(String.raw`Đặt $I=\int_1^{${n+1}}\frac{1}{x}\,dx$. Tính $e^I$.`, n+1, `I=ln(${n+1})-ln1=ln(${n+1}), nên e^I=${n+1}.`, x => Math.abs(Math.log(x)-integral(v=>1/v,1,n+1))<1e-5, 'Nguyên hàm logarit'),
        () => add(String.raw`Tính $\int_0^{\ln(${n+1})}e^x\,dx$.`, n, `Nguyên hàm e^x; thay cận: e^{ln(${n+1})}-1=${n}.`, x => approx(x,integral(Math.exp,0,Math.log(n+1))), 'Nguyên hàm hàm mũ'),
        () => add(String.raw`Biết $F'(x)=${n}\cos x$, $F(0)=0$. Tính $F(\pi/2)$.`, n, `F(x)=${n}sinx+C, F(0)=0 cho C=0. F(π/2)=${n}.`, x => approx(x,integral(v=>n*Math.cos(v),0,Math.PI/2)), 'Nguyên hàm lượng giác'),
        () => add(String.raw`Tính $\int_0^\pi ${n}\sin x\,dx$.`, 2*n, `Nguyên hàm -${n}cosx. Thay cận: -${n}cosπ+${n}cos0=${2*n}.`, x => approx(x,integral(v=>n*Math.sin(v),0,Math.PI)), 'Tích phân lượng giác'),
      ]; cases[family]();
    } else if (code === 'MATH12-DERIVATIVE') {
      const diff=(f,v)=>(f(v+1e-5)-f(v-1e-5))/2e-5;
      const approx=(x,y)=>Math.abs(x-y)<1e-3+1e-7*Math.abs(x);
      const cases = [
        () => add(String.raw`Cho $f(x)=${a}x^3+(${b})x^2+(${c})x$. Tính $f'(${t})$.`, 3*a*t*t+2*b*t+c, `f'(x)=${3*a}x²+(${2*b})x+(${c}); thay x=${t} được ${3*a*t*t+2*b*t+c}.`, x=>approx(x,diff(v=>a*v**3+b*v*v+c*v,t)), 'Đạo hàm đa thức'),
        () => add(String.raw`Cho $f(x)=x^{${n}}$. Tính $f'(2)$.`, n*2**(n-1), `f'(x)=${n}x^{${n-1}}, nên f'(2)=${n*2**(n-1)}.`, x=>approx(x,diff(v=>v**n,2)), 'Đạo hàm lũy thừa'),
        () => add(String.raw`Tìm hệ số góc tiếp tuyến của $y=${polynomial(a,b,c)}$ tại hoành độ $x=${t}$.`, 2*a*t+b, `Hệ số góc k=f'(${t})=${2*a}×(${t})+(${b})=${2*a*t+b}.`, x=>approx(x,diff(v=>a*v*v+b*v+c,t)), 'Tiếp tuyến'),
        () => add(String.raw`Cho $f(x)=${a}x^3+(${b})x^2$. Tính $f''(${t})$.`, 6*a*t+2*b, `f''(x)=${6*a}x+(${2*b}), nên f''(${t})=${6*a*t+2*b}.`, x=>approx(x,diff(v=>3*a*v*v+2*b*v,t)), 'Đạo hàm cấp hai'),
        () => add(String.raw`Hàm số $y=${a}(x-${n})^2+(${c})$ đạt cực tiểu tại hoành độ nào?`, n, `y'=${2*a}(x-${n}); đổi dấu từ âm sang dương tại x=${n}.`, x=>x===n && a*(x-n)**2+c<c+a, 'Cực trị'),
        () => add(String.raw`Tìm giá trị cực đại của $y=-(x-${n})^2+(${a})$.`, a, `-(x-${n})²≤0 nên cực đại bằng ${a}, đạt tại x=${n}.`, x=>x===a, 'Giá trị cực đại'),
        () => add(String.raw`Cho $f(x)=${n}/x$. Tính $f'(1)$.`, -n, `f'(x)=-${n}/x². Do đó f'(1)=${-n}.`, x=>approx(x,diff(v=>n/v,1)), 'Đạo hàm phân thức'),
        () => add(String.raw`Cho $f(x)=${n}\ln x$. Tính $f'(1)$.`, n, `f'(x)=${n}/x với x>0. Tại x=1, giá trị là ${n}.`, x=>approx(x,diff(v=>n*Math.log(v),1)), 'Đạo hàm logarit'),
        () => add(String.raw`Cho $f(x)=${n}e^x$. Tính $f'(0)$.`, n, `f'(x)=${n}e^x, nên f'(0)=${n}.`, x=>approx(x,diff(v=>n*Math.exp(v),0)), 'Đạo hàm hàm mũ'),
        () => add(String.raw`Cho $f(x)=${n}\sin x$. Tính $f'(0)$.`, n, `f'(x)=${n}cosx, nên f'(0)=${n}.`, x=>approx(x,diff(v=>n*Math.sin(v),0)), 'Đạo hàm lượng giác'),
      ]; cases[family]();
    } else if (code === 'MATH12-OPTIMIZATION') {
      const side=n+2;
      const cases = [
        () => add(String.raw`Hình chữ nhật có chu vi ${4*side} m. Diện tích lớn nhất bằng bao nhiêu m²?`, side*side, `Gọi hai cạnh x,y>0: x+y=${2*side}. xy≤((x+y)/2)²=${side*side}, đạt khi x=y=${side}.`, x=>x===side*side, 'Tối ưu diện tích'),
        () => add(String.raw`Một mảnh vườn hình chữ nhật có chu vi ${4*side} m. Khi diện tích lớn nhất, chiều dài một cạnh bằng bao nhiêu m?`, side, `Diện tích x(${2*side}-x) đạt lớn nhất tại x=${side}; mảnh vườn là hình vuông.`, x=>2*(x+x)===4*side && x>0, 'Lập mô hình tối ưu'),
        () => add(String.raw`Lợi nhuận $P(x)=-(x-${n})^2+${100+n}$ (triệu đồng). Tìm lợi nhuận lớn nhất với $x\ge0$.`, 100+n, `P(x)≤${100+n}; dấu bằng khi x=${n}≥0.`, x=>x===100+n, 'Tối ưu lợi nhuận'),
        () => add(String.raw`Lợi nhuận $P(x)=-${a}(x-${n})^2+${100+n}$. Cần chọn $x\ge0$ bằng bao nhiêu để lợi nhuận lớn nhất?`, n, `P'(x)=-${2*a}(x-${n}), đổi dấu dương sang âm tại x=${n}.`, x=>x>=0 && -2*a*(x-n)===0, 'Điểm đạt tối ưu'),
        () => add(String.raw`Chi phí $C(x)=(x-${n})^2+${50+n}$ (triệu đồng), $x\ge0$. Tìm chi phí nhỏ nhất.`, 50+n, `C(x)≥${50+n}, đạt tại x=${n}≥0.`, x=>x===50+n, 'Tối thiểu chi phí'),
        () => add(String.raw`Tấm bìa vuông cạnh ${3*n} cm, cắt bốn hình vuông cạnh $x$ ở góc để gấp hộp không nắp. Tìm $x$ làm thể tích lớn nhất.`, rational(n,2), `V=x(${3*n}-2x)², 0<x<${rational(3*n,2)}. V'=(${3*n}-2x)(${3*n}-6x). Điểm cực đại trong miền là x=${rational(n,2)}.`, x=>x>0&&x<1.5*n&&near((3*n-2*x)*(3*n-6*x),0), 'Tối ưu thể tích'),
        () => add(String.raw`Với $x>0$, tìm giá trị nhỏ nhất của $f(x)=x+${n*n}/x$.`, 2*n, `Bất đẳng thức AM-GM: x+${n*n}/x≥2√${n*n}=${2*n}; đạt tại x=${n}.`, x=>x===n+n*n/n, 'Tối ưu bằng bất đẳng thức'),
        () => add(String.raw`Với $x>0$, hàm số $f(x)=x+${n*n}/x$ đạt giá trị nhỏ nhất tại $x$ nào?`, n, `f'=1-${n*n}/x²=0 cho x=${n}>0; f' đổi dấu âm sang dương.`, x=>x>0&&near(1-n*n/(x*x),0), 'Tối ưu hàm phân thức'),
        () => add(String.raw`Hình trụ kín có thể tích $2\pi\cdot${n**3}$ cm³. Để tổng diện tích toàn phần nhỏ nhất, bán kính đáy bằng bao nhiêu cm?`, n, `V=πr²h cho h=${2*n**3}/r². S=2πr²+${4*n**3}π/r. S'=4πr-${4*n**3}π/r²=0 cho r³=${n**3}, r=${n}; S giảm rồi tăng.`, x=>x>0&&near(4*x-4*n**3/(x*x),0), 'Tối ưu hình trụ'),
        () => add(String.raw`Với $x,y\ge0$, $x^2+y^2=${n*n}$. Tìm giá trị lớn nhất của $xy$.`, rational(n*n,2), `Từ (x-y)²≥0 suy ra 2xy≤x²+y²=${n*n}. Giá trị lớn nhất ${rational(n*n,2)}, đạt khi x=y=${n}/√2.`, x=>near(2*x,n*n), 'Tối ưu có ràng buộc'),
      ]; cases[family]();
    }
  }
  assert.equal(out.length, 120);
  assert.equal(new Set(out.map(q=>q.text)).size, 120, `Duplicate question in ${code}`);
  return out;
}

function seed({ apply = false } = {}) {
  const cfg = readEnv();
  assert.equal(cfg.ASPNETCORE_ENVIRONMENT || 'Development', 'Development', 'This seed is local-development only');
  const db = cfg.MYSQL_DATABASE;
  const scopes = mysql(`SELECT n.center_id,c.center_code,n.subject_id,n.node_id,n.node_code,n.node_name,MIN(q.question_id),COUNT(q.question_id)
    FROM knowledge_nodes n JOIN centers c ON c.center_id=n.center_id JOIN subjects s ON s.center_id=n.center_id AND s.subject_id=n.subject_id
    JOIN questions q ON q.center_id=n.center_id AND q.primary_topic_node_id=n.node_id AND q.status='Active' AND q.is_deleted=0
    WHERE c.center_code IN ('EDUTWIN_A','EDUTWIN_B') AND s.subject_code='MATH' AND n.is_deleted=0 AND n.is_active=1
    GROUP BY n.center_id,c.center_code,n.subject_id,n.node_id,n.node_code,n.node_name ORDER BY c.center_code,n.node_id;`,db)
    .trim().split(/\r?\n/).filter(Boolean).map(row=>{ const [center,centerCode,subject,node,code,name,base,before]=row.split('\t');
      assert.match(node,/^\d+$/);assert.match(base,/^\d+$/);return {center,centerCode,subject,node,code,name,base,before:Number(before)}; });
  assert.equal(scopes.length,18,'Expected nine math topics in each of the two local demo centers');
  const plan = scopes.map(scope=>({...scope,bank:generate(scope.code)}));
  const allIds = plan.flatMap(scope=>scope.bank.map((_,i)=>920000000000+Number(scope.node)*1000+i+1));
  assert.equal(new Set(allIds).size,allIds.length);
  const existingRows=mysql(`SELECT question_id,question_text FROM questions WHERE question_id IN (${allIds.join(',')});`,db).trim();
  const existing=new Map(existingRows ? existingRows.split(/\r?\n/).map(row=>{const at=row.indexOf('\t');return [Number(row.slice(0,at)),row.slice(at+1)];}) : []);
  const report=[]; const statements=[];
  for(const scope of plan) {
    let added=0;
    scope.bank.forEach((q,i)=>{
      const id=920000000000+Number(scope.node)*1000+i+1;
      if(existing.has(id)) { assert.equal(existing.get(id),q.text,'Reserved ID collides with different content');return; }
      const criteria=JSON.stringify({schemaVersion:'1.0',requiredIdeas:[q.focus],learningFocuses:[q.focus],commonErrors:[],scoringNotes:'Đáp án số chính xác; chấp nhận phân số tương đương.'});
      statements.push(`INSERT INTO questions (question_id,center_id,subject_id,primary_topic_node_id,created_by_teacher_id,
        question_type,difficulty,grade_level,question_text,correct_answer,solution,expected_reasoning,grading_criteria,
        max_score,estimated_time_seconds,reasoning_required,language_code,status,visibility,has_image,created_at,updated_at,is_deleted,row_version)
        SELECT ${id},center_id,subject_id,primary_topic_node_id,created_by_teacher_id,'ShortAnswer',${q.difficulty},${GRADES[scope.code]},
        ${sqlString(q.text)},${sqlString(q.answer)},${sqlString(q.solution)},${sqlString(q.solution)},${sqlString(criteria)},
        10,${q.seconds},0,'vi','Active','Shared',0,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6),0,1
        FROM questions WHERE center_id=${sqlString(scope.center)} AND question_id=${scope.base};
        UPDATE questions SET answer_evaluation_mode='NumericRational' WHERE question_id=${id} AND center_id=${sqlString(scope.center)};`);
      added++;
    });
    report.push({center:scope.centerCode,code:scope.code,topic:scope.name,grade:GRADES[scope.code],before:scope.before,added});
  }
  const added=report.reduce((s,r)=>s+r.added,0);
  if(apply && added) mysql(`START TRANSACTION;\n${statements.join('\n')}\nCOMMIT;`,db);
  return {applied:apply,added,topics:report};
}
if(require.main===module) {
  const apply=process.argv.includes('--apply');
  const result=seed({apply});
  const dir=path.resolve(__dirname,'../../scratch');fs.mkdirSync(dir,{recursive:true});
  fs.writeFileSync(path.join(dir,'math-practice-bank-report.json'),JSON.stringify(result,null,2));
  console.log(JSON.stringify(result,null,2));
}
module.exports={generate,seed,GRADES};
