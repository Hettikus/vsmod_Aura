// Fixed pixel grid for the illustrated header. No image requests or animation.
function drawSky() {
  const sky = document.getElementById('landscape').getContext('2d')
  const box = (x,y,w,h,c) => { sky.fillStyle=c; sky.fillRect(Math.floor(x),Math.floor(y),w,h) }
  let seed=13
  const rand=()=> (seed=seed*16807%2147483647)/2147483647
  const dusk=sky.createLinearGradient(0,0,0,63)
  ;['#211939','#423575','#8752a1','#dd83ad','#ffb77f'].forEach((c,i)=>dusk.addColorStop(i/4,c))
  box(0,0,420,68,dusk)
  const glow=sky.createRadialGradient(321,23,1,321,23,61)
  glow.addColorStop(0,'#ffb77eaa')
  glow.addColorStop(.4,'#ff959435')
  glow.addColorStop(1,'#ed729000')
  box(0,0,420,68,glow)
  for(let i=0;i<125;i++){
    let x=rand()*420,y=rand()*35
    box(x,y,1,1,rand()<.4?'#efd8ff':'#c3acef90')
    if(i%17===0){box(x-1,y,3,1,'#ffde98');box(x,y-2,1,5,'#ffde98')}
  }
  for(let x=-10;x<=10;x++)for(let y=-10;y<=10;y++)
    if(x*x+y*y<105 && (x-4)**2+(y+3)**2>85) box(321+x,21+y,1,1,y<6?'#fff5cd':'#ffdc9b')
  for(let i=0;i<46;i++){
    const x=rand()*420,y=22+rand()*19
    for(let n=0;n<6;n++)box(x+rand()*28,y+rand()*3,Math.floor(rand()*21)+3,1,'#ffc1b829')
  }
  function ridge(points,shade,light){
    let noise=0
    for(let n=1;n<points.length;n++){
      const [x0,y0]=points[n-1], [x1,y1]=points[n]
      for(let x=x0;x<x1;x++){
        noise=noise*.79+rand()*1.7-.85
        const y=y0+(y1-y0)*(x-x0)/(x1-x0)+noise
        box(x,y,1,70,shade)
        if(light && (y1>y0)===(x<320))box(x,y,1,1+Math.floor(rand()*4),light)
      }
    }
  }
  ridge([[0,28],[213,39],[240,24],[263,41],[287,30],[302,41],[327,34],[340,44],[376,20],[420,28]],'#795396','#b679ad')
  ridge([[0,42],[187,38],[220,46],[236,39],[261,50],[282,44],[303,52],[350,38],[400,33],[420,48]],'#503974','#754983')
  function tree(x,y,h,c){
    box(x,y-h,1,h,c)
    for(let i=2;i<h*.92;i++){
      const w=Math.floor((i%5===0?.1:.22)*i+rand())
      box(x-w,y-h+i,2*w+1,1,c)
    }
  }
  for(let x=0;x<420;x+=2)tree(x,59-11*Math.cos((x-220)/32),5+rand()*10,'#392b5c')
  ridge([[0,35],[201,39],[245,55],[291,60],[325,57],[353,38],[362,32],[375,35],[398,48],[420,39]],'#2a2049')
  // An old watchtower on the eastern ridge.
  for(const [x,y,w] of [[351,30,6],[359,21,8],[367,28,5]]){
    box(x,y,w,38-y,'#281d44'); box(x,y,2,38-y,'#46305d')
    for(let i=0;i<w+3;i++){
      const d=Math.floor(i*.48)
      box(x+Math.floor(w/2)-d,y-w-3+i,d*2+1,1,'#231b40')
    }
    box(x+2,y+2,1,3,'#ffce87'); box(x+w-2,y+6,1,2,'#ffcd85')
  }
  box(363,5,1,8,'#251935');box(364,5,6,2,'#ec9376');box(368,6,5,1,'#ec9376')
  for(let x=0;x<430;x+=3) {
    const y=68-14*Math.cos((x-185)/37)
    tree(x,y,5+rand()*14,'#201a39')
    box(x-1,y,4,50,'#201a39')
  }
  for(const [x,h] of [[182,48],[201,35],[220,21],[239,14],[347,13],[373,16],[387,32],[398,25],[405,52],[418,39]])
    tree(x,70,h,'#151326')
  for(let i=0;i<53;i++)box(rand()*420,rand()*68,1,1,'#ffda88')
  const logo=document.getElementById('logo').getContext('2d')
  for(let y=-15;y<=15;y++)for(let x=-15;x<=15;x++){
    let a=Math.abs(x), b=Math.abs(y)
    if((a+1)*(b+1)<19 || a===b&&a<8 || a+b<7){
      logo.fillStyle=a+b<5?'#fff5cf':a+b<10?'#ffda88':'#dfa158'
      logo.fillRect(15+x,15+y,1,1)
    }
  }
}
// Decorative feather for the summary, independent of the exported icon.
function drawFeather(){
  const c=document.getElementById('glyph')
  c.width=c.height=20
  const g=c.getContext('2d')
  const rows=['...............4444','.............443334','...........44333224','.........4433324124','........43333242224','......4433332422214','.....4333322431114','....4333322432244','....43232243224','...4322224322114','...322124322114','..432214221114','..32214211144','..321411144','..1141144','...41','..41','.41','11']
  rows.forEach((s,y)=>[...s].forEach((v,x)=>{
    if(v!=='.'){g.fillStyle=['','#985c31','#da8839','#ffbf53','#fff1ac'][v];g.fillRect(x+1,y+1,1,1)}
  }))
}
drawSky()
