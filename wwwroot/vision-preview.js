import {FaceLandmarker,ImageSegmenter,FilesetResolver} from './vision/vision_bundle.mjs';
const el=id=>document.getElementById(id),canvas=el('previewCanvas'),ctx=canvas.getContext('2d'),video=el('cameraVideo'),maskCanvas=document.createElement('canvas'),maskCtx=maskCanvas.getContext('2d');
let faceModel,hairModel,loading,stream=null,portrait=null,raf=0,lastAnalysis=0,landmarks=null,hairMask=null,styles=[],mode='IMAGE',active=false,faceHistory=[],lastShape='';
const status=text=>el('visionStatus').textContent=text;
window.addEventListener('gellez-catalog',e=>{styles=e.detail;renderRecommendations();});
async function models(){if(faceModel&&hairModel)return;if(loading)return loading;loading=(async()=>{status('Loading the face and hair models. This first download may take a moment.');const files=await FilesetResolver.forVisionTasks('https://cdn.jsdelivr.net/npm/@mediapipe/tasks-vision@0.10.35/wasm');faceModel=await FaceLandmarker.createFromOptions(files,{baseOptions:{modelAssetPath:'/vision/face_landmarker.task',delegate:'CPU'},runningMode:'IMAGE',numFaces:2,minFaceDetectionConfidence:.55,minFacePresenceConfidence:.55,minTrackingConfidence:.5});hairModel=await ImageSegmenter.createFromOptions(files,{baseOptions:{modelAssetPath:'/vision/hair_segmenter.tflite',delegate:'CPU'},runningMode:'IMAGE',outputCategoryMask:false,outputConfidenceMasks:true});})().catch(error=>{loading=null;throw error;});return loading;}
async function setMode(next){if(mode===next)return;await faceModel.setOptions({runningMode:next});await hairModel.setOptions({runningMode:next});mode=next;}
function distance(a,b){return Math.hypot((a.x-b.x)*canvas.width,(a.y-b.y)*canvas.height);}
function shape(points){const cheek=distance(points[234],points[454]),height=distance(points[10],points[152]),jaw=distance(points[172],points[397]),forehead=distance(points[127],points[356]);if(cheek<=0)return 'Oval';const ratio=height/cheek;if(ratio>1.6)return 'Oblong';if(forehead>jaw*1.2&&jaw/cheek<.85)return 'Heart';if(jaw/cheek>.88&&ratio<1.5)return 'Square';if(ratio<1.27)return 'Round';return 'Oval';}
function renderRecommendations(){
 const list=el('recommendationList'), message=el('recommendationStatus');
 list.replaceChildren();
 if(!lastShape){
  message.textContent='Use the camera or a clear portrait with one person to get suggestions.';
  return;
 }
 const collection=el('recommendationCollection').value, length=el('recommendationLength').value;
 const available=styles.filter(style=>(!collection||style.audience===collection)&&(!length||style.length===length));
 const matches=available.filter(style=>style.faces.includes(lastShape)).sort((a,b)=>a.faces.length-b.faces.length);
 if(!matches.length){
  message.textContent='No '+lastShape.toLowerCase()+' face-shape matches with those preferences. Try a different collection or length.';
  return;
 }
 message.textContent='Suggested for an estimated '+lastShape.toLowerCase()+' face shape. Choose a haircut to try it on.';
 const families=new Set();
 const varied=matches.filter(style=>{
  if(families.has(style.overlay))return false;
  families.add(style.overlay);
  return true;
 });
 for(const style of varied.slice(0,3)){
  const button=document.createElement('button');
  button.type='button';
  button.className='small-button';
  button.textContent=style.name;
  button.dataset.recommendedStyle=style.id;
  button.setAttribute('aria-pressed',String(el('previewStyle').value===style.id));
  list.append(button);
 }
}
function resetFace(){
 landmarks=null;
 faceHistory=[];
 if(lastShape){
  lastShape='';
  renderRecommendations();
 }
}
function acceptFace(result){
 if(result.faceLandmarks.length!==1){
  resetFace();
  el('faceResult').textContent=result.faceLandmarks.length>1?'More than one face found. Use a portrait with one person.':'No clear face found. Face the camera in good light.';
  return;
 }
 landmarks=result.faceLandmarks[0];
 faceHistory.push(shape(landmarks));
 if(faceHistory.length>7)faceHistory.shift();
 const counts=faceHistory.reduce((totals,estimate)=>(totals[estimate]=(totals[estimate]||0)+1,totals),{});
 const estimate=Object.keys(counts).sort((a,b)=>counts[b]-counts[a])[0];
 el('faceResult').textContent='Estimated face shape: '+estimate+'.';
 if(estimate!==lastShape){
  lastShape=estimate;
  renderRecommendations();
  window.dispatchEvent(new CustomEvent('gellez-face',{detail:estimate}));
 }
}
el('recommendationCollection').onchange=renderRecommendations;
el('recommendationLength').onchange=renderRecommendations;
el('recommendationList').onclick=event=>{
 const button=event.target.closest('[data-recommended-style]');
 if(!button||!landmarks)return;
 el('previewStyle').value=button.dataset.recommendedStyle;
 el('previewStyle').dispatchEvent(new Event('change'));
};
function acceptMask(result){try{const mask=result.confidenceMasks?.[1];if(mask)hairMask={width:mask.width,height:mask.height,data:new Float32Array(mask.getAsFloat32Array())};}finally{result.close();}}
function analyze(source,timestamp){const result=mode==='VIDEO'?faceModel.detectForVideo(source,timestamp):faceModel.detect(source);acceptFace(result);const segmentation=mode==='VIDEO'?hairModel.segmentForVideo(source,timestamp):hairModel.segment(source);acceptMask(segmentation);}
function colorHair(){const color=el('hairColor').value;if(!color||!hairMask||!landmarks)return;const r=parseInt(color.slice(1,3),16),g=parseInt(color.slice(3,5),16),b=parseInt(color.slice(5,7),16);maskCanvas.width=hairMask.width;maskCanvas.height=hairMask.height;const image=maskCtx.createImageData(hairMask.width,hairMask.height);for(let i=0;i<hairMask.data.length;i++){const offset=i*4,p=Math.max(0,Math.min(1,(hairMask.data[i]-.35)/.5));image.data[offset]=r;image.data[offset+1]=g;image.data[offset+2]=b;image.data[offset+3]=Math.round(p*180);}maskCtx.putImageData(image,0,0);ctx.save();ctx.globalCompositeOperation='color';ctx.drawImage(maskCanvas,0,0,canvas.width,canvas.height);ctx.restore();}
function drawHaircut(){const style=styles.find(s=>s.id===el('previewStyle').value);if(!style||!landmarks)return;const p=landmarks,left=p[234],right=p[454],forehead=p[10],chin=p[152],scale=Number(el('overlayScale').value),offset=Number(el('overlayOffset').value),width=distance(left,right)*scale,height=distance(forehead,chin)*scale,cx=(left.x+right.x)*canvas.width/2,top=forehead.y*canvas.height+offset,angle=Math.atan2((p[263].y-p[33].y)*canvas.height,(p[263].x-p[33].x)*canvas.width);const family=style.overlay;const short=['fade','taper','pixie','two-block'].includes(family),long=!short&&!['bob','lob'].includes(family);const length=short?height*.45:family==='bob'?height*1.02:family==='lob'?height*1.45:height*1.85;const half=width*(short?.58:.7),hairColor=el('hairColor').value||'#34271f';
 ctx.save();ctx.translate(cx,top);ctx.rotate(angle);const gradient=ctx.createLinearGradient(-half,0,half,length);gradient.addColorStop(0,hairColor);gradient.addColorStop(.55,hairColor);gradient.addColorStop(1,'#221a16');ctx.fillStyle=gradient;
 // The outer silhouette and inner face opening form a transparent face cutout.
 ctx.beginPath();ctx.moveTo(-half,length);ctx.bezierCurveTo(-half*1.2,height*.4,-half*.95,-height*.5,0,-height*.5);ctx.bezierCurveTo(half*.95,-height*.5,half*1.2,height*.4,half,length);if(['wolf','mullet','octopus','butterfly','surfer'].includes(family)){for(let i=6;i>=-6;i--)ctx.lineTo(i*half/6,length+(i%2?height*.12:-height*.08));}else ctx.quadraticCurveTo(0,length+height*.1,-half,length);ctx.closePath();ctx.moveTo(width*.45,height*.49);ctx.ellipse(0,height*.49,width*.45,height*.53,0,0,Math.PI*2);ctx.fill('evenodd');
 // Distinct fringe shapes keep short, parted, layered, and cropped previews recognisable.
 ctx.beginPath();if(['curtain','layered','butterfly','lob','bob'].includes(family)){ctx.moveTo(-half*.9,height*.4);ctx.bezierCurveTo(-half,-height*.25,-width*.12,-height*.35,0,-height*.12);ctx.bezierCurveTo(-width*.2,height*.12,-width*.3,height*.05,-half*.9,height*.4);ctx.moveTo(half*.9,height*.4);ctx.bezierCurveTo(half,-height*.25,width*.12,-height*.35,0,-height*.12);ctx.bezierCurveTo(width*.2,height*.12,width*.3,height*.05,half*.9,height*.4);}else if(family==='fade'){ctx.moveTo(-half*.8,0);ctx.quadraticCurveTo(0,-height*.29,half*.8,0);ctx.lineTo(half*.7,height*.04);ctx.quadraticCurveTo(0,-height*.12,-half*.7,height*.04);}else if(family==='pixie'){ctx.moveTo(-half,height*.12);ctx.bezierCurveTo(-half,-height*.38,half*.6,-height*.38,half*.8,-height*.06);ctx.quadraticCurveTo(width*.1,height*.26,-half,height*.12);}else{ctx.moveTo(-half*.87,height*.12);ctx.bezierCurveTo(-half*.85,-height*.36,half*.8,-height*.36,half*.87,height*.1);for(let i=5;i>=-5;i--)ctx.lineTo(i*half*.17,height*(i%2?.16:.06));}ctx.closePath();ctx.fill();
 ctx.strokeStyle='#ffffff22';ctx.lineWidth=Math.max(1,width*.012);for(let i=-3;i<=3;i++){ctx.beginPath();ctx.moveTo(i*width*.11,-height*.24);ctx.quadraticCurveTo(i*width*.16,height*.12,i*width*.16,short?height*.1:Math.min(length,height));ctx.stroke();}ctx.restore();}
function draw(){if(!active)return;const source=stream?video:portrait;if(!source)return;ctx.clearRect(0,0,canvas.width,canvas.height);ctx.drawImage(source,0,0,canvas.width,canvas.height);colorHair();drawHaircut();}
function frame(timestamp){if(!stream||!active)return;draw();if(timestamp-lastAnalysis>650&&video.readyState>=2){lastAnalysis=timestamp;try{analyze(video,timestamp);status('Live preview active. Use Stop camera when finished.');}catch{status('Analysis paused. Improve the lighting or stop and restart the camera.');}}raf=requestAnimationFrame(frame);}
function stop(){cancelAnimationFrame(raf);if(stream)stream.getTracks().forEach(t=>t.stop());stream=null;video.srcObject=null;el('stopCamera').disabled=true;el('startCamera').disabled=false;if(!portrait){active=false;resetFace();hairMask=null;ctx.clearRect(0,0,canvas.width,canvas.height);el('cameraEmpty').hidden=false;el('faceResult').textContent='';}status('Camera stopped. Portraits are not uploaded automatically.');}
el('startCamera').onclick=async()=>{try{el('startCamera').disabled=true;await models();stop();portrait=null;await setMode('VIDEO');stream=await navigator.mediaDevices.getUserMedia({video:{facingMode:'user',width:{ideal:640},height:{ideal:480}},audio:false});video.srcObject=stream;await video.play();canvas.width=video.videoWidth||640;canvas.height=video.videoHeight||480;active=true;resetFace();hairMask=null;el('cameraEmpty').hidden=true;el('stopCamera').disabled=false;el('startCamera').disabled=true;lastAnalysis=0;raf=requestAnimationFrame(frame);}catch(error){stop();status(error.name==='NotAllowedError'?'Camera access was not allowed. You can upload a portrait instead.':'Camera or model loading failed. Check your connection and try again, or upload a portrait.');}};
el('stopCamera').onclick=stop;
el('portraitFile').onchange=async()=>{const file=el('portraitFile').files[0];if(!file)return;if(!['image/jpeg','image/png','image/webp'].includes(file.type)||file.size>8*1024*1024){status('Choose a JPG, PNG, or WebP portrait under 8 MB.');return;}stop();try{await models();await setMode('IMAGE');const url=URL.createObjectURL(file);const image=new Image();image.src=url;try{await image.decode();}finally{URL.revokeObjectURL(url);}if(image.width<40||image.height<40||image.width*image.height>40000000)throw new Error('Image size unsupported');const factor=Math.min(1,960/Math.max(image.width,image.height));canvas.width=Math.round(image.width*factor);canvas.height=Math.round(image.height*factor);const resized=document.createElement('canvas');resized.width=canvas.width;resized.height=canvas.height;resized.getContext('2d').drawImage(image,0,0,resized.width,resized.height);portrait=resized;active=true;resetFace();hairMask=null;el('cameraEmpty').hidden=true;analyze(portrait,performance.now());draw();status('Photo processed on your device. Adjust the haircut and color, then choose Book this look.');}catch{status('Could not process this portrait. Try a smaller, clear front-facing image.');}};
['previewStyle','hairColor','overlayScale','overlayOffset'].forEach(id=>el(id).addEventListener('input',draw));el('previewStyle').addEventListener('change',()=>{
 draw();
 for(const button of el('recommendationList').children){
  button.setAttribute('aria-pressed',String(button.dataset.recommendedStyle===el('previewStyle').value));
 }
});el('hairColor').addEventListener('change',draw);
window.addEventListener('gellez-salon-page',event=>{
 if(event.detail==='/try-on'||!stream)return;
 if(video.readyState>=2&&active){
  const frame=document.createElement('canvas');
  frame.width=canvas.width;
  frame.height=canvas.height;
  frame.getContext('2d').drawImage(video,0,0,frame.width,frame.height);
  portrait=frame;
 }
 stop();
});
document.addEventListener('visibilitychange',()=>{if(document.hidden&&stream)stop();});window.addEventListener('pagehide',stop);
window.GellezPreview={capture(){if(!active||!landmarks)return null;draw();const snapshot=document.createElement('canvas');const factor=Math.min(1,400/Math.max(canvas.width,canvas.height));snapshot.width=Math.round(canvas.width*factor);snapshot.height=Math.round(canvas.height*factor);snapshot.getContext('2d').drawImage(canvas,0,0,snapshot.width,snapshot.height);return snapshot.toDataURL('image/png');}};
