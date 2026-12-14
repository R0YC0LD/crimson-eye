// Üç geçiş: Scene gözü hücre başına 2x3 örnekle boyar, Cells bu altı örneğe şekilce en yakın
// karakteri seçer, PS karakterleri tam çözünürlükte basar.
cbuffer Settings:register(b0){float4 U[20];};
#define uResolution U[0].xy
#define uMouse U[0].zw
#define uTime U[1].x
#define uStage U[1].y
#define uScale U[1].z
#define uMorph U[1].w
#define uSquint U[2].x
#define uClosed U[2].y
#define uStorm U[2].z
#define uWave U[2].w
#define uTears U[3].x
#define uScar U[3].y
#define uNoise U[3].z
#define uBeatWave U[3].w
#define uColor U[4].xyz
#define uWide U[4].w
#define uAudio U[5]
#define uAudioBeat U[6].x
#define uMusicPhase U[6].y
#define uMusicStrength U[6].z
#define uPupil U[6].w
#define uTextOpacity U[7].x
#define uTextMix U[7].y
#define uProgress U[7].z
#define uSlit U[7].w
#define uCell U[8].xy
#define uGrid U[8].zw
#define uBreath U[9].x
#define uTear U[9].y
#define uView U[9].zw
#define uTired U[16].x
#define uFade U[16].y
#define uLight U[16].zw

Texture2D uAtlas:register(t0);
Texture2D uInput:register(t1);
Texture2D uText:register(t2);
Texture2D uRandom:register(t3);
Texture2D uOldText:register(t4);
Texture2D uMatch:register(t5);
SamplerState clamped:register(s0);
SamplerState wrapped:register(s1);

static const float PI=3.14159265359,EYE=1.10;
// Yazı varken iris biraz büyür ki bebeğin çevresinde mühürlere yer kalsın.
#define IRIS (0.375*(1.+0.12*uTextOpacity))

float4 VS(uint id:SV_VertexID):SV_POSITION{return float4(id==2?3.:-1.,id==1?3.:-1.,0.,1.);}

float hash(float2 p){return frac(sin(dot(p,float2(127.1,311.7)))*43758.5453);}
float4 noise(float2 p){return uRandom.SampleLevel(wrapped,p/256.,0);}
float ridge(float v){return 1.-abs(2.*v-1.);}
float bell(float d,float width){d/=width;return exp(-d*d);}
float2 turn(float a,float2 v){float c=cos(a),s=sin(a);return float2(c*v.x-s*v.y,s*v.x+c*v.y);}
float musicBand(float index){index=clamp(floor(index),0.,23.);float4 bins=U[10+int(index/4.)];return bins[uint(index)%4u];}

// Üst ve alt kapak kenarı. Kapaklar bakışın yüksekliğini izler; iç köşe solda, dış köşe biraz yukarıdadır.
float2 lids(float x){
  float u=clamp(x/1.02,-1.,1.),side=1.-u*u;
  float upper=pow(max(0.,1.-pow(abs(u+0.11*side),2.1)),0.78);
  float lower=pow(max(0.,1.-pow(abs(u-0.17*side),2.3)),0.92);
  float top=upper*(0.385*(1.+uWide*0.20)*(1.-0.42*uSquint)+uMouse.y*0.075);
  float bottom=-lower*(0.315*(1.+uWide*0.08)*(1.-0.34*uSquint)-uMouse.y*0.035);
  float meet=bottom*0.84;
  return float2(lerp(top,meet,uClosed),lerp(bottom,meet,uClosed))+0.05*u;
}
float3 lookAxis(){return normalize(float3(uMouse*float2(0.46,0.30),1.));}
// Derinlik kayması: imleç yana gidince göz çukuru bir yöne, öne çıkan kaş ve yanak öbür yöne kayar.
float2 relief(float2 p){return p-uView*(0.085*exp(-dot(p,p)*1.15)-0.030);}
static const float BALL=0.030;
float2 toIris(float2 p){
  p-=uView*BALL;
  float3 n=normalize(float3(p/EYE,sqrt(max(0.001,1.-dot(p,p)/(EYE*EYE)))));
  float3 gaze=lookAxis(),right=normalize(cross(float3(0.,1.,0.),gaze)),up=cross(gaze,right);
  float2 q=float2(dot(n,right),dot(n,up));
  // İris kürenin yüzeyinde değil içindedir: ortası kenarından derinde kalır ve bakış açısıyla kayar.
  q+=(gaze.xy*0.10-uView*0.035)*saturate(1.-dot(q,q)/(IRIS*IRIS));
  return dot(n,gaze)<0.?float2(9.,9.):q;
}
float2 pupilShape(){return float2(lerp(1.,0.30,uSlit),lerp(1.,1.75,uSlit));}

// Virgül biçimli mühürler ve tutulma kanatları. Yazı gelip bebek büyüyünce kalan halkaya sığacak biçimi alırlar.
float sigil(float2 q,float k){
  float s=0.,packed=smoothstep(0.05,0.45,uTextOpacity);
  float low=uPupil+0.035,high=0.90,mid=(low+high)*0.5,half0=max(0.02,(high-low)*0.5);
  if(uStage>0.5&&uStage<3.5){
    [loop] for(int i=0;i<int(uStage+0.5);i++){
      float2 c=turn(-float(i)*2.*PI/uStage-uTime*0.18,q);
      float disk=1.-smoothstep(0.048,0.057,length(c-float2(0.,0.250)));
      float2 h=c-float2(-0.048,0.222);
      float hook=(1.-smoothstep(0.013,0.025,abs(length(h)-0.082)))*(1.-smoothstep(0.20,0.245,c.y))*smoothstep(-0.10,-0.03,c.x);
      float t=atan2(-c.x,c.y)/1.15,tail=saturate(t);
      float body=half0*0.80*(1.-tail)*(1.-0.35*tail),path=mid+half0*0.62*tail*tail;
      float ribbon=(1.-smoothstep(body-0.012,body+0.018,abs(k-path)))*step(0.,t)*step(t,1.);
      float head=1.-smoothstep(half0*0.80,half0*0.80+0.03,length(c/IRIS-float2(0.,mid)));
      s=max(s,lerp(max(disk,hook),max(head,ribbon),packed));
    }
  }else if(uStage>3.5&&uStage<4.5){
    float spin=atan2(q.y,q.x)+uTime*0.28;
    k=lerp(k,lerp(0.30,0.90,saturate((k-low)/(0.95-low))),packed);
    s=smoothstep(0.12,0.26,sin(3.*spin+k*4.4))*smoothstep(0.30,0.42,k)*(1.-smoothstep(0.78,0.88,k));
    s=max(s,bell(k-0.80,0.035));
  }
  return s;
}
float3 blackHole(float2 ip,float k){
  // Diferansiyel dönüş: merkeze yakın madde daha hızlı döner.
  float2 q=turn(0.5,ip)/IRIS;q.y*=1.9;
  float r=length(q),a=atan2(q.y,q.x),edge=uPupil;
  float flow=a*1.5+uTime*0.5/max(0.22,r)+4.*log(max(0.05,r));
  float2 ring=float2(cos(flow),sin(flow));
  float gas=ridge(noise(ring*4.+r*7.).r)*0.55+ridge(noise(ring*9.+r*22.+40.).g)*0.45;
  float disk=smoothstep(edge*0.95,edge*1.35,r)*exp(-max(0.,r-edge*1.3)*2.1);
  float doppler=0.55+0.75*saturate(0.5-0.5*cos(a+0.4));
  float3 heat=lerp(uColor,float3(1.,0.86,0.70),saturate(disk*gas*1.1-0.15));
  float3 c=heat*disk*pow(gas,3.0)*3.4*doppler;
  // Arkadan bükülen ışık, gölgenin çevresinde ince halka olarak görünür.
  c=lerp(c,0.,(1.-smoothstep(edge*0.90,edge*0.97,k))*step(0.,0.35-abs(q.y)*0.2));
  c+=lerp(uColor,1.,0.50)*bell(k-edge*1.04,0.024)*1.1;
  c+=smoothstep(0.965,1.,hash(floor(ip*95.)))*smoothstep(0.5,0.9,k)*0.55;
  return c;
}
float3 iris(float2 ip,float ir,float2 light){
  float k=ir/IRIS;
  float2 dir=ip/max(ir,0.0001);
  if(uStage>5.5){
    float3 hole=blackHole(turn(uMorph*(1.-k)*6.,ip),k);
    return hole*(1.-smoothstep(0.86,1.,k)*0.85)*(1.-uMorph);
  }
  dir=turn(uMorph*(1.-k)*5.,dir);
  float edge=min(0.93,uPupil/length(dir/pupilShape()));
  float w=saturate((k-edge)/(1.-edge));
  // Lifler göz bebeğinden dışa uzanır; bebek büyüyünce gerçekteki gibi sıkışır.
  float warp=noise(dir*3.+w*1.6+9.).r-0.5;
  float2 d=turn(warp*0.42,dir);
  float a1=ridge(noise(d*(6.5+w*1.2)).r),a2=ridge(noise(d*(12.+w*2.)+57.).g),a3=noise(d*(21.+w*3.)+113.).b;
  float fiber=a1*a1*0.52+a2*a2*0.40+a3*0.26;
  float ring=0.30+0.16*(noise(dir*5.+20.).g-0.5);
  float collar=bell(w-ring,0.075),inner=1.-smoothstep(ring-0.04,ring+0.10,w);
  float crypt=smoothstep(0.56,0.80,noise(d*(6.+w*3.2)+31.).b)*smoothstep(ring-0.1,ring+0.05,w)*(1.-smoothstep(0.62,0.85,w));
  fiber=pow(saturate(fiber),2.0)*2.5;
  float3 c=uColor*(0.045+fiber*1.02);
  c=lerp(c,(uColor*0.75+float3(0.34,0.20,0.10))*(0.16+fiber*1.12),inner*0.60);
  c+=(uColor*0.55+float3(0.30,0.20,0.14))*collar*fiber*0.55;
  c*=1.-crypt*0.78;
  if(uStage>4.5){
    // Ejder: sürüngen irisindeki pullu doku.
    float2 s=float2(atan2(dir.y,dir.x)*7.,w*7.+0.6*noise(dir*4.).r);
    float2 cell=frac(float2(s.x+0.5*floor(s.y),s.y))-0.5;
    float plate=1.-smoothstep(0.28,0.5,max(abs(cell.x),abs(cell.y)));
    c=c*(0.45+0.85*plate)+lerp(uColor,float3(1.,0.75,0.35),0.45)*bell(w,0.22)*0.55*(0.5+fiber);
  }
  // Spektrum iris liflerinin içinde yükselir; iki yarı simetriktir.
  float level=musicBand(acos(clamp(dir.y,-1.,1.))/PI*23.99)*uMusicStrength;
  c+=lerp(uColor,1.,0.22)*fiber*level*(1.-smoothstep(level*0.85,level*0.85+0.14,w))*1.5;
  c*=1.+uAudioBeat*uMusicStrength*0.22;
  // İris çukurdur: ışığın karşı tarafı aydınlanır.
  c*=(0.52+1.10*saturate(0.5-0.62*dot(ip/IRIS,light)))*(1.+0.55*uTextOpacity);
  c*=1.-smoothstep(0.80,1.,k)*0.88;
  c*=1.-sigil(ip,k)*(1.-uMorph)*0.96;
  c*=smoothstep(edge,edge+0.045,k);
  // Bebeğin iç duvarı: ışığın karşısında kalan kenar hafifçe seçilir, delik derin görünür.
  c+=uColor*bell(k-edge+0.055,0.045)*step(k,edge+0.02)*saturate(-dot(dir,light)+0.15)*0.16*(1.-uTextOpacity);
  return c;
}
float3 eyeball(float2 p,float above,float below,float2 light){
  float2 b=p-uView*BALL;
  float3 n=float3(b/EYE,0.);n.z=sqrt(max(0.02,1.-dot(n.xy,n.xy)));
  float2 ip=toIris(p);
  float ir=length(ip),ia=atan2(ip.y,ip.x);
  float lit=0.07+0.98*pow(saturate(dot(n,normalize(float3(light*0.80,1.)))),2.1);
  // Damarlar köşelerden irise doğru incelir, bas vuruşunda kızarır.
  float2 vp=ip*float2(9.,13.);vp+=(noise(vp*0.8).rg-0.5)*5.;
  float reach=smoothstep(0.44,0.95,ir);
  float vein=pow(ridge(noise(vp).r),9.)*reach*1.15+pow(ridge(noise(vp*2.1+70.).g),11.)*reach*0.75;
  float3 white=lerp(float3(0.74,0.705,0.68),float3(0.74,0.46,0.42),smoothstep(0.45,1.02,abs(p.x))*0.72);
  white*=0.94+0.12*noise(ip*22.).b;
  white=lerp(white,uColor*float3(0.62,0.40,0.40)+float3(0.10,0.,0.),saturate(vein*(0.85+1.7*uTired+uAudioBeat*uMusicStrength*0.9)));
  white=lerp(white,float3(0.74,0.40,0.36),0.26*uTired*smoothstep(0.40,0.90,ir));
  // İç köşedeki pembe doku.
  float corner=1.-smoothstep(0.085,0.17,length((p-float2(-0.955,-0.045))*float2(1.,1.25)));
  white=lerp(white,float3(0.62,0.27,0.25)*(0.75+0.5*noise(p*60.).r),corner*0.9);
  float edge=smoothstep(IRIS*0.965,IRIS*1.03,ir);
  float3 c=lerp(iris(ip,ir,light),white,edge)*lit;
  c*=1.-bell(ir-IRIS*1.02,0.030)*0.32;
  // Üst kapağın ve kirpiklerin gölgesi.
  float fringe=noise(float2(p.x*34.,3.)).r*0.05;
  float cast=lerp(0.23,0.11,uTextOpacity);
  c*=lerp(0.14,0.34,uTextOpacity)+lerp(0.86,0.66,uTextOpacity)*smoothstep(0.,cast,above-fringe+0.01);
  c*=0.40+0.60*smoothstep(0.02,0.15,below);
  c*=0.52+0.48*smoothstep(0.,0.14,min(above,below));
  // Kornea: pencere yansıması, alt yanda ikinci zayıf ışık, üstte gökyüzü parlaması.
  float2 centre=lookAxis().xy*EYE+uView*BALL;
  float cornea=1.-smoothstep(IRIS*0.94,IRIS*1.06,ir);
  float2 h=(p-centre-float2(-0.135,0.125)-uLight*0.085+uMouse*float2(0.035,0.03)-uView*0.030);
  h=turn(-0.10,h);h.x+=h.y*h.y*1.1;h.y+=h.x*h.x*0.9;
  float2 pane=abs(h)-float2(0.060,0.076);
  float window=(1.-smoothstep(-0.006,0.012,max(pane.x,pane.y)))*smoothstep(0.004,0.011,abs(h.x+0.004))*smoothstep(0.004,0.011,abs(h.y-0.008));
  float clear=smoothstep(0.,0.05,above);
  c+=float3(0.96,0.98,1.)*window*1.25*clear*(1.-uTextOpacity);
  c+=float3(0.60,0.66,0.72)*bell(length((p-centre-float2(0.155,-0.165)-uLight*0.085)*float2(1.,1.5)),0.050)*0.34*(1.-uTextOpacity);
  c+=float3(0.30,0.35,0.40)*cornea*smoothstep(-0.02,0.36,ip.y)*0.10*clear*(1.-0.8*uTextOpacity);
  c+=float3(0.9,0.92,0.95)*pow(saturate(dot(n,normalize(float3(-0.62,0.30,1.)))),220.)*0.35*(1.-cornea)*clear;
  // Alt kapağın kalınlığı: küreyle deri arasında ıslak, pembe bir basamak.
  float ledge=(1.-smoothstep(0.020,0.032,below))*(1.-smoothstep(0.80,1.,abs(p.x)));
  c=lerp(c,float3(0.36,0.19,0.18)*(0.65+0.5*saturate(below*40.))*(1.-0.35*abs(p.x)),ledge*0.85);
  // Alt kapak boyunca gözyaşı çizgisi.
  float wet=bell(below-0.036,0.010)*(0.30+0.70*pow(noise(float2(p.x*15.,60.)).g,2.));
  c+=float3(0.86,0.86,0.88)*wet*0.75*(1.-smoothstep(0.80,1.,abs(p.x)));
  return c;
}
// Kirpik sırası: yön, aşağı kapanan kapakta yukarıdan aşağıya döner.
float lashes(float2 p,float upper,float count,float size,float seed){
  float swing=upper>0.5?lerp(1.,-0.75,smoothstep(0.35,0.95,uClosed)):-1.;
  float lift=abs(swing)<0.22?0.22*(swing<0.?-1.:1.):swing;
  float x=p.x,t=0.;
  [unroll] for(int i=0;i<3;i++){
    float2 l=lids(x);
    float u=x/1.02;
    t=saturate((p.y-(upper>0.5?l.x:l.y))/(size*lift*(0.55+0.45*smoothstep(-1.,0.5,u))));
    x=p.x-(u*0.75+0.10)*size*pow(t,1.7)*0.95;
  }
  float at=x*count,id=floor(at);
  float rnd=hash(float2(id,seed)),longness=0.55+0.45*hash(float2(id,seed+3.));
  float offset=abs(frac(at)-0.5-(rnd-0.5)*0.55-(hash(float2(id,seed+7.))-0.5)*t*0.9);
  float width=lerp(0.30,0.05,t/longness);
  float inside=step(0.0005,t)*step(t,longness)*step(abs(x),upper>0.5?0.99:0.90);
  return inside*(1.-smoothstep(width*(0.6-0.45*t),width*(1.+0.8*t),offset))*(1.-0.35*t);
}
float3 skin(float2 p,float2 l,float2 light){
  float u=p.x/1.02,arch=sqrt(max(0.,1.-u*u*0.80));
  float up=p.y-l.x,down=l.y-p.y;
  bool over=p.y>(l.x+l.y)*0.5;
  // Köşelerin dışında kapak çizgisi biter; uzaklık köşeden ölçülür ki deri yana bant gibi uzamasın.
  float past=max(0.,abs(p.x)-0.90);past*=past/(past+0.16);
  up=length(float2(up,past))*(up<0.?-1.:1.);down=length(float2(down,past))*(down<0.?-1.:1.);
  float shade=0.5,fold=0.;
  if(over){
    float crease=(0.055+0.105*arch)*(1.+0.95*uClosed+0.25*uSquint);
    float e=up/crease;
    // Kapağın altındaki kornea kabarıklığı bakışla gezer; kapalıyken baktığı yönde öne çıkar.
    float2 gazeFlat=lookAxis().xy*EYE;
    float2 bulge=p-gazeFlat*float2(1.15,0.9);
    float ball=bell(length(bulge*float2(1.,1.18)),0.21);
    float ring=bell(length(bulge*float2(1.,1.18)),0.42);
    float lead=clamp(dot(bulge,normalize(gazeFlat+1e-4))*5.,-1.,1.);
    // Kabarık: baktığı yönde öne çıkar, çevresinde hafif gölge çukuru ki kapak altında belli olsun.
    shade=0.46+0.34*saturate(e)*(1.-0.45*uClosed)+(0.36*ball+0.20*ball*lead-0.12*(ring-ball))*uClosed;
    float beyond=max(0.,e-1.);
    shade=lerp(shade,0.40+0.46*bell(beyond-0.75,0.85),smoothstep(0.90,1.30,e));
    fold=bell(e-1.,0.11)*(1.-0.25*uClosed)*smoothstep(1.12,0.80,abs(u));
    fold+=bell(e-2.5-0.35*sin(u*2.),0.16)*0.16;
  }else{
    float e=down/(0.05+0.13*arch);
    shade=0.58-0.14*smoothstep(0.,2.2,e);
    fold=0.;
    shade+=0.30*bell(down-0.016,0.012)*(1.-uClosed*0.6);
  }
  // Dış köşeden açılan ince çizgiler.
  float2 q=p-float2(1.0,0.06);
  float rays=pow(ridge(noise(float2(atan2(q.y,max(0.02,q.x))*5.,8.)).r),6.)*smoothstep(0.02,0.12,q.x)*(1.-smoothstep(0.2,0.52,q.x));
  fold+=rays*(0.35+0.4*uSquint);
  // Gözenek ve kırışık kabartısı: aynı dokunun ışık yönündeki farkı.
  float2 g=p*46.,s=light*0.65;
  float bump=noise(g).r-noise(g+s).r+0.7*(noise(g*2.1+30.).g-noise(g*2.1+30.+s).g);
  float broad=noise(p*9.+4.).b-0.5;
  shade=(shade+bump*0.24+broad*0.16)*(1.-saturate(fold)*0.74);
  float3 tone=lerp(float3(0.60,0.50,0.46),uColor*0.62,0.26);
  tone=lerp(tone,uColor*0.50+float3(0.16,0.05,0.05),0.42*bell(min(abs(up),abs(down)),0.10)*(1.-smoothstep(0.85,1.10,abs(p.x))));
  // Göz çukuru: burun köşesi ve kaş altı gömülür, kapağın kabarık sırtı öne çıkar.
  shade*=1.-0.42*bell(length((p-float2(-1.02,0.20))*float2(1.,0.75)),0.30);
  shade*=1.-0.30*bell(length((p-float2(0.15,0.60))*float2(0.55,1.)),0.16);
  if(over)shade+=0.16*bell(up-0.060-0.045*arch,0.040)*smoothstep(0.98,0.45,abs(u-dot(light,float2(0.25,0.))))*(1.-0.5*uClosed);
  else shade*=1.-(0.07+0.10*uTired)*smoothstep(0.02,0.52,down);
  // Karşıtlık, düz duran deriyi kabartılı bir yüzeye çevirir.
  shade=pow(max(0.,shade*1.42),1.75);
  float3 c=tone*shade;
  float far=length((p-float2(0.02,0.05))/float2(1.42,0.86));
  far+=0.16*(noise(p*3.+90.).r-0.5);
  c*=exp(-pow(max(0.,far),2.2)*1.55)*(1.0+0.30*dot(p,light)*0.8)*(0.74+0.08*uBreath);
  // Kaş: kılların yönü dışa doğru yatar.
  float by=0.80+0.10*arch-0.10*smoothstep(0.2,1.2,p.x)+uWide*0.04-uSquint*0.06;
  float brow=bell(p.y-by-0.03,0.060)*smoothstep(-1.20,-0.85,p.x)*(1.-smoothstep(0.80,1.30,p.x));
  float hair=ridge(noise(float2(p.x*30.-(p.y-by)*70.,(p.y-by)*9.+p.x*3.)).r);
  c*=1.-brow*(0.18+0.72*hair);
  return c;
}
float3 ripple(inout float2 p,float age,float speed,float strength){
  float r=length(p),d=r-age*speed,fade=saturate(1.-age/1.65);
  float crest=bell(d,0.085)*fade;
  p+=p/max(r,0.02)*sin(d*42.)*crest*0.030*strength;
  return uColor*crest*saturate(sin(d*42.))*0.16*strength;
}
float3 scene(float2 p){
  float2 light=normalize(float2(-0.50,0.80));
  float3 add=0.;
  [branch] if(uWave<1.65)add+=ripple(p,uWave,1.35,1.);
  [branch] if(uBeatWave<1.2&&uMusicStrength>0.)add+=ripple(p,uBeatWave,1.6,0.35*uMusicStrength);
  [branch] if(dot(p,p)>5.5)return add;
  p=relief(p);
  p.y*=1.-0.012*uBreath;
  float2 l=lids(p.x);
  float above=l.x-p.y,below=p.y-l.y;
  float open=abs(p.x)<1.02?smoothstep(-0.006,0.010,min(above,below)):0.;
  float3 c=0.;
  [branch] if(open<0.999)c=skin(p,l,light);
  [branch] if(open>0.001)c=lerp(c,eyeball(p,above,below,light),open);
  // Kapak kenarındaki koyu kirpik dibi.
  float rim=bell(above,0.016)*(1.-smoothstep(0.95,1.03,abs(p.x)));
  c*=1.-rim*0.80;
  c*=1.-bell(below,0.008)*0.35*(1.-smoothstep(0.85,1.,abs(p.x)));
  [branch] if(abs(p.x)<1.35&&p.y<0.80&&p.y>-0.75){
    float hair=max(lashes(p,1.,30.,0.27,1.),lashes(p,1.,21.,0.31,11.));
    c*=1.-hair*0.93;
    c+=float3(0.30,0.27,0.27)*hair*0.10;
    c*=1.-lashes(p,0.,19.,0.12,23.)*0.70;
  }
  [branch] if(uScar>0.5){
    float along=abs(p.y-0.05),x=p.x-0.42+0.16*p.y+0.016*sin(p.y*17.)+0.010*sin(p.y*41.);
    float cut=(1.-open)*smoothstep(0.98,0.70,along)*smoothstep(0.08,0.20,along);
    c=lerp(c,float3(0.62,0.40,0.38)*0.62+uColor*0.12,bell(x,0.015)*cut*0.50);
    c*=1.-(bell(x-0.026,0.011)+bell(x+0.024,0.009)*0.6)*cut*0.60;
  }
  // Alt kapaktan süzülen damla, ardında ıslak iz bırakır.
  [branch] if(uTears>0.5&&uTear<1.){
    float root=lids(-0.20).y,head=root-0.02-0.78*uTear*uTear;
    float path=-0.20+0.030*sin(p.y*7.+1.)+0.012*sin(p.y*19.);
    float x=p.x-path,tail=step(p.y,root+0.01)*smoothstep(head-0.01,head+0.03,p.y);
    float fade=1.-smoothstep(0.75,1.,uTear);
    c=lerp(c,uColor*float3(0.34,0.20,0.20),bell(x,0.017)*tail*0.85*fade);
    float2 b=float2(x,(p.y-head)*(p.y>head?0.55:1.));
    float drop=1.-smoothstep(0.026,0.036,length(b));
    c=lerp(c,uColor*(0.36+0.5*saturate(-b.y*22.)),drop*fade);
    c+=bell(length(b-float2(-0.010,0.010)),0.009)*fade*0.9;
  }
  // Müzikte gözün çevresinde ince çizgiler yükselir.
  [branch] if(uMusicStrength>0.&&uAudio.x>0.01){
    float2 o=p/float2(1.30,0.80);
    float r=length(o),slot=(atan2(abs(o.x),o.y))/PI*48.;
    float level=musicBand(slot*0.5);
    float line0=1.-smoothstep(0.07,0.20,abs(frac(slot)-0.5));
    c+=uColor*line0*smoothstep(1.02,1.04,r)*(1.-smoothstep(1.03+level*0.13,1.05+level*0.13,r))*(0.04+level*0.17)*saturate(uAudio.x*2.)*uMusicStrength;
  }
  return max(c+add,0.);
}
float2 toEye(float2 pixel){float2 p=(pixel*2.-uResolution)/uResolution.y/uScale;return float2(p.x,-p.y);}

float4 Scene(float4 position:SV_POSITION):SV_TARGET{
  float2 p=toEye(position.xy/float2(2.,3.)*uCell);
  float3 c;
  [branch] if(uStorm>0.){
    float r=length(p);
    p=turn(-uStorm*1.9*exp(-r*1.3)*sin(uTime*13.-r*5.),p);
    float2 shift=float2(uStorm*0.024,0.);
    c=float3(scene(p+shift).r,scene(p).g,scene(p-shift).b);
  }else c=scene(p);
  return float4(1.-exp(-c*1.55),1.);
}

// Alan derinliği: odak göz küresindedir, kaşa ve yanağa doğru görüntü yumuşar.
float3 focused(int2 at,float blur){
  float3 s=uInput.Load(int3(at,0)).rgb;
  [branch] if(blur>0.25){
    float2 size=uGrid*float2(2.,3.),uv=(at+0.5)/size,r=blur/size;
    [unroll] for(int i=0;i<8;i++){
      float a=i*PI*0.25+0.3;
      s+=uInput.SampleLevel(clamped,uv+float2(cos(a),sin(a))*r*(i%2?1.:0.55),0).rgb;
    }
    s/=9.;
  }
  return s;
}
float4 Cells(float4 position:SV_POSITION):SV_TARGET{
  int2 cell=int2(position.xy);
  float2 place=relief(toEye((cell+0.5)*uCell))-float2(0.,0.02);
  float blur=uStorm>0.?0.:smoothstep(0.95,1.75,length(place/float2(1.02,0.52)))*uResolution.y*uScale*0.5*0.045/uCell.y*3.;
  // Müzik çubukları odakta kalır.
  if(uMusicStrength>0.&&uAudio.x>0.01){float ring=length(place/float2(1.30,0.80));blur*=1.-smoothstep(0.97,1.01,ring)*(1.-smoothstep(1.20,1.26,ring));}
  float3 c=0.;
  float v[6],top=0.0001,mean=0.;
  [unroll] for(int i=0;i<6;i++){
    float3 s=focused(cell*int2(2,3)+int2(i%2,i/2),blur);
    c+=s/6.;
    v[i]=pow(max(s.r,max(s.g,s.b)),0.72);
    top=max(top,v[i]);mean+=v[i]/6.;
  }
  [branch] if(uNoise>0.5&&hash(float2(cell.x,2.))>0.90&&length(toEye((cell+0.5)*uCell)/float2(1.15,0.62))>1.){
    float rain=pow(saturate(sin(-cell.y*0.060+uTime*(0.25+hash(float2(cell.x,0.))*0.5)+cell.x*4.)),24.)*0.075*(1.-saturate(top*5.));
    c+=uColor*rain;top=max(top,rain*2.5);
    [unroll] for(int j=0;j<6;j++)v[j]=max(v[j],rain*2.5*hash(float2(cell.x*6.+j,cell.y)));
  }
  // Hücre içi karşıtlık artırılır ki kenarlar eğik ve dik karakterlerle izlenebilsin.
  float index=0.,dither=(hash(cell)-0.5)*0.55;
  [unroll] for(int n=0;n<6;n++){
    float level=pow(v[n]/top,1.55)*top;
    index=index*6.+clamp(floor(level*5.+0.5+dither),0.,5.);
  }
  float4 near=uMatch.Load(uint3(uint(index)%216u,uint(index)/216u,0));
  float pick=hash(cell+17.),glyph=pick<0.42?near.r:pick<0.72?near.g:near.b;
  // Karakterin doluluğu ile istenen parlaklık arasındaki fark mürekkep tonuyla kapatılır.
  float light=max(c.r,max(c.g,c.b)),ink=clamp(pow(light,0.80)/(near.a*0.80+0.10),0.10,1.18);
  // Alfada tam kısım karakter sırası, kesir kısmı hücre zemininin parlaklığıdır.
  return float4(c/max(light,0.001)*ink,(top<0.035?0.:floor(glyph*255.+0.5))+min(15.,floor(light*16.))/16.);
}

float3 overlay(float3 back,float2 pixel){
  float2 p=relief(toEye(pixel));
  p.y*=1.-0.012*uBreath;
  if(abs(p.x)>0.95||abs(p.y)>0.75)return back;
  float2 l=lids(p.x),q=toIris(p)/pupilShape()/(uPupil*IRIS);
  float r=length(q);
  if(r>1.02)return back;
  float lid=smoothstep(0.,0.02,min(l.x-p.y,p.y-l.y));
  float3 tone=lerp(uColor,0.86,0.58);
  // Yazı bebeğin dibinde durur, imleçle birlikte kenara göre hafifçe kayar.
  float2 t=q-uView*0.035,uv=float2(t.x,-t.y)*0.5+0.5;
  float ink=r<1.?lerp(uOldText.SampleLevel(clamped,uv,0).r,uText.SampleLevel(clamped,uv,0).r,uTextMix):0.;
  float3 c=lerp(back,tone,saturate(ink*1.15)*uTextOpacity*lid);
  if(uProgress>=0.){
    float turnAt=frac(atan2(q.x,q.y)/(2.*PI)+1.);
    float aa=2./(uResolution.y*uScale*uPupil*IRIS);
    float track=1.-smoothstep(0.014,0.014+aa,abs(r-0.962));
    float done=turnAt<uProgress?0.95:0.16;
    c=lerp(c,tone,track*done*uTextOpacity*lid);
  }
  return c;
}

float4 PS(float4 position:SV_POSITION):SV_TARGET{
  float2 pixel=position.xy;
  [branch] if(uStorm>0.){
    float row=floor(pixel.y/17.);
    pixel.x+=floor((hash(float2(row,floor(uTime*19.)))-0.5)*150.*uStorm*step(0.65,hash(float2(row,floor(uTime*8.)))));
  }
  int2 size=int2(uCell),cell=int2(floor(pixel/uCell)),local=int2(floor(pixel))-cell*size;
  float4 s=uInput.Load(int3(cell,0));
  float3 c=0.;
  float top=max(s.r,max(s.g,s.b));
  [branch] if(top>0.002){
    float glyph=s.a;
    [branch] if(uStorm>0.)glyph=lerp(floor(glyph),floor(hash(cell+floor(uTime*24.))*94.)+1.,step(1.-uStorm*0.28,hash(cell+floor(uTime*10.))));
    float light=frac(s.a),ink=uAtlas.Load(int3(int(glyph)*size.x+local.x,local.y,0)).r;
    c=s.rgb*ink+s.rgb/top*light*0.22;
  }
  [branch] if(uTextOpacity>0.002)c=overlay(c,position.xy);
  return float4(c*uFade,1.);
}
