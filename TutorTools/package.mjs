import fs from 'node:fs';
import path from 'node:path';
import {execFileSync} from 'node:child_process';
import {fileURLToPath} from 'node:url';

const root=fileURLToPath(new URL('../',import.meta.url));
const output=path.join(root,'Library/UnityTutor');
fs.mkdirSync(output,{recursive:true});
const stage=fs.mkdtempSync(path.join(output,'pack-'));
const pkg=path.join(stage,'package'), editor=path.join(pkg,'Editor');
fs.mkdirSync(editor,{recursive:true});
const metadata={name:'com.xeylox.tutor-study',displayName:'Tutor Study',version:'1.0.0',
  description:'Spaced review and live scene inspection for Unity projects.',
  unity:'6000.3',dependencies:{'com.unity.modules.physics':'1.0.0','com.unity.modules.ai':'1.0.0'}};
fs.writeFileSync(path.join(pkg,'package.json'),JSON.stringify(metadata,null,2));
for(const file of ['Review.cs','StudyWindow.cs','UnityTutorWatch.cs','TutorStudy.Editor.asmdef']){
  for(const suffix of ['','.meta']){
    const source=path.join(root,'Assets/Editor/TutorStudy',file+suffix);
    fs.copyFileSync(source,path.join(editor,file+suffix));
  }
}
fs.copyFileSync(path.join(root,'Assets/Editor/TutorStudy.meta'),path.join(pkg,'Editor.meta'));
fs.writeFileSync(path.join(pkg,'README.md'),`# Tutor Study

Open Tools > Unity Tutor > Spaced Review or Live Watch.
The two built-in questions are used when no local decks exist.
Add JSON decks under TutorialPacks/Practice at the project root.
Review history stays in UserSettings. Pin an object in Live Watch to
inspect recent Play mode samples. Scene guides are optional. Never install
alongside a source copy of TutorStudy.Editor in the same project.
`);
const archive=path.join(output,metadata.name+'-'+metadata.version+'.tgz');
execFileSync('tar',['-czf',archive,'-C',stage,'package']);
fs.rmSync(stage,{recursive:true});
console.log(archive);