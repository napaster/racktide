const collator=new Intl.Collator('en',{numeric:true,sensitivity:'base'});
const clean=value=>String(value??'').replace(/\s+/g,' ').trim();
const key=value=>clean(value).toLowerCase();
const empty=value=>!value||value==='—'||value==='–';
function numeric(value){
  if(/^\d{1,3}(\.\d{1,3}){3}$/.test(value)){const parts=value.split('.').map(Number);if(parts.every(n=>n<=255))return parts.reduce((n,p)=>n*256+p,0);}
  if(/^-?\d+(\.\d+)?$/.test(value))return Number(value);
  const speed=value.match(/^(\d+(?:\.\d+)?)\s*(bps|Kbps|Mbps|Gbps|Tbps)$/i);
  if(speed)return Number(speed[1])*({bps:1,kbps:1e3,mbps:1e6,gbps:1e9,tbps:1e12})[speed[2].toLowerCase()];
  return null;
}
export function compareColumnValues(a,b,descending=false){
  a=clean(a);b=clean(b);if(empty(a)||empty(b))return Number(empty(a))-Number(empty(b));
  const x=numeric(a),y=numeric(b),value=x!==null&&y!==null?x-y:collator.compare(a,b);
  return descending?-value:value;
}
export function matchesColumnFilter(value,filter,choice=value){
  return (!filter?.text||key(value).includes(key(filter.text)))&&!filter?.excluded?.has(key(choice));
}
export function columnChoices(rows,filters,column,readValue=(row,i)=>row[i],readChoice=readValue){
  const options=new Map();
  for(const row of rows){
    if(!filters.every((filter,i)=>i===column||matchesColumnFilter(readValue(row,i),filter,readChoice(row,i))))continue;
    const text=clean(readChoice(row,column));if(!options.has(key(text)))options.set(key(text),text);
  }
  return [...options].sort((a,b)=>collator.compare(a[1],b[1]));
}

const settings=new Map(),instances=new Map();let sequence=0;
export function enhanceColumnTables(root,scope){
  for(const [table,controller]of instances)if(!table.isConnected||(table.closest('dialog')&&!table.closest('dialog').open)){controller.destroy();instances.delete(table);}
  root.querySelectorAll('table').forEach((table,index)=>{
    if(instances.has(table)){instances.get(table).refresh();return;}
    const headings=[...table.tHead?.rows[0]?.cells??[]],body=table.tBodies[0];if(!headings.length||!body)return;
    const labels=headings.map(h=>clean(h.textContent)),id=JSON.stringify([scope,index,labels]);
    if(!settings.has(id))settings.set(id,{sort:-1,descending:false,filters:labels.map(()=>({text:'',excluded:new Set()}))});
    const config=settings.get(id),rows=[...body.rows].filter(r=>r.cells.length===headings.length&&!r.querySelector('td.empty')),menus=[],sortButtons=[],filterButtons=[];
    const blank=document.createElement('tr');blank.className='column-empty';const blankCell=document.createElement('td');blankCell.colSpan=headings.length;blankCell.className='empty';blankCell.textContent='No matching records.';blank.append(blankCell);
    if(!rows.length)body.replaceChildren(blank);
    const cell=(row,column)=>row.cells[column],value=(row,column)=>clean(cell(row,column).dataset.filterValue??cell(row,column).dataset.columnValue??cell(row,column).innerText),choice=(row,column)=>clean(cell(row,column).dataset.columnValue??cell(row,column).innerText),sortValue=(row,column)=>cell(row,column).dataset.sortValue??choice(row,column);
    function refresh(){
      const sorted=rows.map((row,index)=>({row,index}));
      if(config.sort>=0)sorted.sort((a,b)=>compareColumnValues(sortValue(a.row,config.sort),sortValue(b.row,config.sort),config.descending)||a.index-b.index);
      const current=[...body.rows].filter(r=>r!==blank);
      if(sorted.some((r,i)=>current[i]!==r.row))for(const {row}of sorted)body.append(row);
      let shown=0;for(const {row}of sorted){const visible=config.filters.every((f,i)=>matchesColumnFilter(value(row,i),f,choice(row,i)));row.hidden=!visible;if(visible)shown++;}
      blank.hidden=shown>0;if(!blank.isConnected)body.append(blank);
      headings.forEach((h,i)=>{h.setAttribute('aria-sort',config.sort===i?(config.descending?'descending':'ascending'):'none');sortButtons[i]?.querySelector('.column-direction')?.replaceChildren(document.createTextNode(config.sort===i?(config.descending?'↓':'↑'):'↕'));const f=config.filters[i];filterButtons[i]?.classList.toggle('active',!!f.text||f.excluded.size>0);});
    }
    function hide(menu){if(typeof menu.hidePopover==='function'){if(menu.matches(':popover-open'))menu.hidePopover();}else menu.hidden=true;}
    headings.forEach((heading,column)=>{
      const label=labels[column],controls=document.createElement('div');controls.className='column-heading';
      const sort=document.createElement('button');sort.type='button';sort.className='column-sort';sort.setAttribute('aria-label','Sort by '+label);sort.textContent=label;
      const direction=document.createElement('span');direction.className='column-direction';direction.setAttribute('aria-hidden','true');direction.textContent='↕';sort.append(direction);
      sort.addEventListener('click',()=>{config.descending=config.sort===column?!config.descending:false;config.sort=column;refresh();});
      const filter=document.createElement('button');filter.type='button';filter.className='column-filter';filter.setAttribute('aria-label','Filter '+label);filter.setAttribute('aria-expanded','false');
      filter.innerHTML='<svg viewBox="0 0 16 16" width="14" height="14" aria-hidden="true"><path d="M2 3h12L9.5 8v4L6.5 14V8Z" fill="none" stroke="currentColor" stroke-width="1.3" stroke-linejoin="round"/></svg>';
      const menu=document.createElement('div');menu.id='column-menu-'+(++sequence);menu.className='column-menu';menu.setAttribute('popover','auto');menu.setAttribute('role','dialog');menu.setAttribute('aria-label','Filter '+label+' column');filter.setAttribute('aria-controls',menu.id);
      if(typeof menu.showPopover!=='function'){menu.hidden=true;menu.classList.add('fallback');}
      const title=document.createElement('strong');title.textContent=label;menu.append(title);
      const input=document.createElement('input');input.type='search';input.autocomplete='off';input.placeholder='Contains…';input.setAttribute('aria-label','Filter '+label+' values');input.value=config.filters[column].text;menu.append(input);
      const list=document.createElement('div');list.className='column-choices';menu.append(list);
      const actions=document.createElement('div');actions.className='column-filter-actions';
      const clear=document.createElement('button');clear.type='button';clear.className='button';clear.textContent='Clear filter';clear.addEventListener('click',()=>{const options=columnChoices(rows,config.filters,column,value,choice);config.filters[column]={text:'',excluded:new Set(options.length<=16?options.map(([id])=>id):[])};input.value='';populate();refresh();});
      const all=document.createElement('button');all.type='button';all.className='button';all.textContent='Select all';all.addEventListener('click',()=>{config.filters[column]={text:'',excluded:new Set()};input.value='';populate();refresh();});
      const done=document.createElement('button');done.type='button';done.className='button primary';done.textContent='Done';done.addEventListener('click',()=>{hide(menu);filter.focus({preventScroll:true});});actions.append(clear,all,done);menu.append(actions);
      function populate(){
        list.replaceChildren();const options=columnChoices(rows,config.filters,column,value,choice);
        all.hidden=options.length>16||options.length===0;clear.title=options.length<=16?'Deselect all values':'Clear text filter';
        if(options.length>16)return;
        for(const [value,text]of options){
          const option=document.createElement('label');option.className='column-choice';const check=document.createElement('input');check.type='checkbox';check.checked=!config.filters[column].excluded.has(value);
          check.addEventListener('change',()=>{const excluded=config.filters[column].excluded;if(check.checked)excluded.delete(value);else excluded.add(value);refresh();});
          const caption=document.createElement('span');caption.textContent=empty(text)?'Empty':text;option.append(check,caption);list.append(option);
        }
      }
      input.addEventListener('input',()=>{config.filters[column].text=input.value;refresh();});
      menu.addEventListener('keydown',event=>{if(event.key==='Escape'){event.preventDefault();event.stopPropagation();hide(menu);filter.focus({preventScroll:true});}});
      menu.addEventListener('toggle',event=>filter.setAttribute('aria-expanded',String(event.newState==='open')));
      filter.addEventListener('click',()=>{
        if(menu.matches(':popover-open')||(!menu.hidden&&typeof menu.showPopover!=='function')){hide(menu);return;}
        for(const controller of instances.values())controller.hideMenus();
        populate();const r=filter.getBoundingClientRect(),top=Math.max(8,Math.min(innerHeight-320,r.bottom+6));menu.style.left=Math.max(8,Math.min(innerWidth-300,r.left-240))+'px';menu.style.top=top+'px';menu.style.maxHeight=Math.max(180,innerHeight-top-12)+'px';
        if(typeof menu.showPopover==='function')menu.showPopover();else menu.hidden=false;
        filter.setAttribute('aria-expanded','true');input.focus({preventScroll:true});
      });
      controls.append(sort,filter);heading.replaceChildren(controls);(table.closest('dialog')||document.body).append(menu);
      menus.push(menu);sortButtons.push(sort);filterButtons.push(filter);
    });
    instances.set(table,{refresh,hideMenus(){menus.forEach(hide);},destroy(){menus.forEach(menu=>{hide(menu);menu.remove();});}});refresh();
  });
}
