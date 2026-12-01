import test from 'node:test';
import assert from 'node:assert/strict';
import {compareColumnValues,matchesColumnFilter,columnChoices} from '../Web/columns.js';

test('IP columns sort numerically across subnet boundaries',()=>{
  assert.deepEqual(['10.0.1.1','10.0.0.10','10.0.0.2'].sort(compareColumnValues),['10.0.0.2','10.0.0.10','10.0.1.1']);
});
test('rack labels use natural numeric order',()=>{
  assert.ok(compareColumnValues('R9 · U8','R10 · U2')<0);assert.ok(compareColumnValues('R10 · U2','R10 · U12')<0);
});
test('missing values remain last in both sort directions',()=>{
  for(const descending of [false,true]){assert.ok(compareColumnValues('—','10.0.0.2',descending)>0);assert.ok(compareColumnValues('10.0.0.2','',descending)<0);}
});
test('capacities sort by magnitude and not unit text',()=>{
  assert.ok(compareColumnValues('900 Mbps','10 Gbps')<0);assert.ok(compareColumnValues('1 Tbps','400 Gbps')>0);
});
test('column text filters combine with checked category values',()=>{
  const filter={text:'server',excluded:new Set(['off'])};
  assert.equal(matchesColumnFilter('R228 System X SERVER',filter,'On'),true);
  assert.equal(matchesColumnFilter('R228 System X server',filter,'Off'),false);
  assert.equal(matchesColumnFilter('R450 Router',filter,'On'),false);
});
test('clearing one filter restores its values without changing other column filters',()=>{
  const customer={text:'Bermuda',excluded:new Set()},status={text:'',excluded:new Set(['off'])};
  assert.equal(matchesColumnFilter('Bermuda Triangle',customer)&&matchesColumnFilter('Off',status),false);
  status.excluded.clear();assert.equal(matchesColumnFilter('Bermuda Triangle',customer)&&matchesColumnFilter('Off',status),true);
  assert.equal(matchesColumnFilter('Other customer',customer),false);
});

test('column choices reflect other filters while retaining unchecked choices in their own column',()=>{
  const rows=[['Switch','1 U','-'],['Firewall','1 U','-'],['System X','3 U','A'],['System X','7 U','B'],['RISC','7 U','A']];
  const filters=[{text:'System X',excluded:new Set()},{text:'',excluded:new Set(['3 u','7 u'])},{text:'',excluded:new Set()}];
  assert.deepEqual(columnChoices(rows,filters,1).map(([,label])=>label),['3 U','7 U']);
  filters[2].text='A';assert.deepEqual(columnChoices(rows,filters,1).map(([,label])=>label),['3 U']);
  filters[1].excluded.clear();assert.deepEqual(columnChoices(rows,filters,2).map(([,label])=>label),['A','B']);
  assert.equal(matchesColumnFilter('-',filters[2]),false);
});
