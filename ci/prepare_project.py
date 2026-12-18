import os, re, shutil, sys, hashlib, struct

SRC = '/tmp/huss_repo/overlay'
DST = sys.argv[1]

# 1. Copy overlay assets
for root, dirs, files in os.walk(SRC):
    rel = os.path.relpath(root, SRC)
    if rel.startswith('Assets/Plugins/Control-Freak-2/Scripts/Editor-Scripts'):
        continue
    out = os.path.join(DST, rel)
    os.makedirs(out, exist_ok=True)
    for f in files:
        shutil.copy2(os.path.join(root, f), os.path.join(out, f))

# 2. Replace UnityEngine.Input calls in HUSS scripts with CF2Input
script_dir = os.path.join(DST, 'Assets/Scripts/Assembly-CSharp')
pat = re.compile(r'(?<![A-Za-z0-9_.])Input\.')
changed = []
for name in sorted(os.listdir(script_dir)):
    if not name.endswith('.cs'):
        continue
    p = os.path.join(script_dir, name)
    s = open(p, encoding='utf-8-sig').read()
    new, n = pat.subn('ControlFreak2.CF2Input.', s)
    if n:
        open(p, 'w', encoding='utf-8').write(new)
        changed.append((name, n))
print('input files patched:', len(changed), 'calls:', sum(n for _, n in changed))

# 3. Patch PlayerScript: analog CF2 axes for movement and dash direction
p = os.path.join(script_dir, 'PlayerScript.cs')
s = open(p, encoding='utf-8').read()
old_move = '''\t\tif (Singleton<InputManager>.Instance.GetActionKey(InputAction.MoveForward))
\t\t{
\t\t\tvector = base.transform.forward;
\t\t}
\t\tif (Singleton<InputManager>.Instance.GetActionKey(InputAction.MoveBackward))
\t\t{
\t\t\tvector = -base.transform.forward;
\t\t}
\t\tif (Singleton<InputManager>.Instance.GetActionKey(InputAction.MoveLeft))
\t\t{
\t\t\tvector2 = -base.transform.right;
\t\t}
\t\tif (Singleton<InputManager>.Instance.GetActionKey(InputAction.MoveRight))
\t\t{
\t\t\tvector2 = base.transform.right;
\t\t}
\t\tmoving = (vector + vector2).sqrMagnitude > 0.001f;'''
new_move = '''\t\tfloat cfForward = ControlFreak2.CF2Input.GetAxis("Forward");
\t\tfloat cfStrafe = ControlFreak2.CF2Input.GetAxis("Strafe");
\t\tvector = base.transform.forward * cfForward;
\t\tvector2 = base.transform.right * cfStrafe;
\t\tmoving = (vector + vector2).sqrMagnitude > 0.001f;'''
assert old_move in s, 'move block missing'
s = s.replace(old_move, new_move, 1)
s = s.replace('\t\t\t\tsensitivity = 1f;', '\t\t\t\tsensitivity = Mathf.Clamp((vector + vector2).magnitude, 0f, 1f);', 1)
s = s.replace('sensitivity = (sensitivityActive ? Mathf.Clamp((vector + vector2).magnitude, 0f, 1f) : 1f);', 'sensitivity = Mathf.Clamp((vector + vector2).magnitude, 0f, 1f);')
s = s.replace('sensitivity = (sensitivityActive ? Mathf.Clamp((vector2 + vector).magnitude, 0f, 1f) : 1f);', 'sensitivity = Mathf.Clamp((vector + vector2).magnitude, 0f, 1f);')

start = s.index('\tprivate Vector3 GetInputDirection()')
end = s.index('\tprivate IEnumerator PerformDash()', start)
new_dir = '''\tprivate Vector3 GetInputDirection()
\t{
\t\tfloat cfForward = ControlFreak2.CF2Input.GetAxis("Forward");
\t\tfloat cfStrafe = ControlFreak2.CF2Input.GetAxis("Strafe");
\t\tif (cfForward == 0f && cfStrafe == 0f)
\t\t{
\t\t\tif (ControlFreak2.CF2Input.GetKey(KeyCode.W)) cfForward += 1f;
\t\t\tif (ControlFreak2.CF2Input.GetKey(KeyCode.S)) cfForward -= 1f;
\t\t\tif (ControlFreak2.CF2Input.GetKey(KeyCode.D)) cfStrafe += 1f;
\t\t\tif (ControlFreak2.CF2Input.GetKey(KeyCode.A)) cfStrafe -= 1f;
\t\t}
\t\tVector3 vector = base.transform.forward * cfForward + base.transform.right * cfStrafe;
\t\tvector.y = 0f;
\t\tif (vector.sqrMagnitude < 0.001f)
\t\t{
\t\t\tvector = base.transform.forward;
\t\t}
\t\treturn vector.normalized;
\t}

'''
s = s[:start] + new_dir + s[end:]
open(p, 'w', encoding='utf-8').write(s)
print('PlayerScript patched')

# 4. Fix duplicate scene GUIDs and EditorBuildSettings
scene_dir = os.path.join(DST, 'Assets/Scene')
ebs_path = os.path.join(DST, 'ProjectSettings/EditorBuildSettings.asset')
ebs = open(ebs_path).read()
seen = {}
for m in re.finditer(r'^guid: ([0-9a-f]{32})', open(ebs_path).read(), re.M):
    pass
for f in sorted(os.listdir(scene_dir)):
    if not f.endswith('.unity.meta'):
        continue
    meta_path = os.path.join(scene_dir, f)
    txt = open(meta_path).read()
    g = re.search(r'^guid: ([0-9a-f]{32})', txt, re.M).group(1)
    scene_path = 'Assets/Scene/' + f[:-5]
    if g in seen:
        newg = hashlib.md5(scene_path.encode()).hexdigest()
        txt = re.sub(r'^guid: [0-9a-f]{32}', 'guid: ' + newg, txt, count=1, flags=re.M)
        open(meta_path, 'w').write(txt)
        old_entry = '  - enabled: 1\n    path: ' + scene_path + '\n    guid: ' + g
        new_entry = '  - enabled: 1\n    path: ' + scene_path + '\n    guid: ' + newg
        assert old_entry in ebs, 'entry missing for ' + scene_path
        ebs = ebs.replace(old_entry, new_entry, 1)
        print('new scene guid', scene_path, newg)
    seen[g] = scene_path
open(ebs_path, 'w').write(ebs)

# 5. Fix DLL IMAGE_FILE_DLL flag
for root, dirs, files in os.walk(os.path.join(DST, 'Assets')):
    for f in files:
        if not f.endswith('.dll'):
            continue
        p2 = os.path.join(root, f)
        b = bytearray(open(p2, 'rb').read())
        if b[:2] != b'MZ':
            continue
        pe = struct.unpack_from('<I', b, 0x3c)[0]
        if b[pe:pe+4] != b'PE\0\0':
            continue
        off = pe + 22
        ch = struct.unpack_from('<H', b, off)[0]
        if not (ch & 0x2000):
            struct.pack_into('<H', b, off, ch | 0x2000)
            open(p2, 'wb').write(b)
            print('fixed dll flag', p2)

# 6. Validate no TMP_ChatInput got mangled
bad = []
for root, dirs, files in os.walk(script_dir):
    for f in files:
        if f.endswith('.cs'):
            t = open(os.path.join(root, f), encoding='utf-8', errors='ignore').read()
            if 'ControlFreak2.CF2Input.onSubmit' in t or 'ControlFreak2.CF2Input.text' in t:
                bad.append(f)
print('bad TMP replacements:', bad)
