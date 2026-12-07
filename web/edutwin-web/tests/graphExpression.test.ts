import test from 'node:test';
import assert from 'node:assert/strict';
import {compileCurve, plotCurve} from '../src/utils/graphExpression.ts';

test('graph syntax: radian functions, exponent precedence and common notation', () => {
  for (const [s,v] of [['sin(π/2)+cos(0)',2],['tan(0)+log(100)+ln(e)',3],
    ['2^3^2',512],['-x^2',-4],['2^-2',0.25],['y = 2x + √(x²)',6],
    ['f(x)=(x+1)(x-1)',3]] as const)
    assert.ok(Math.abs(compileCurve(s)(2)-v)<1e-10,s);
  for(const s of ['x²+y²=1','sin(x','2+','foo(x)','2 3','x;1']) assert.throws(()=>compileCurve(s));
});
test('oscillating curve samples only its real domain',()=>{
  const f=compileCurve('(x^2)^(1/6)+0.9*(4-x^2)^(0.5)*sin(40*x)');
  assert.ok(Number.isNaN(f(3)));
  let count=0;
  assert.equal(plotCurve(f,-8,8,-6,6,1040,(a,_b,c)=>{assert.ok(a>=-2 && c<=2); count++;}),'');
  assert.ok(count>240);
});
test('sampled and off-grid poles split branches; visible values above 100 remain',()=>{
  for(const pole of [2,2.003]) {
    let left=false,right=false;
    plotCurve(x=>1/(x-pole),-8,8,-6,6,1040,(a,_b,c)=>{assert.ok(c<pole || a>pole); left ||= c<pole;right ||= a>pole;});
    assert.ok(left && right);
  }
  assert.equal(plotCurve(()=>150,-1,1,-200,200,100,()=>{}),'');
  assert.match(plotCurve(()=>NaN,-1,1,-6,6,100,()=>{}),/giá trị thực/);
});
