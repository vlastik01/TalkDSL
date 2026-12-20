"""Print *-TalkDSL/Tests/*.cs from git repositories cloned next to TalkDSL."""
import os
import sys

talkdsl = os.path.abspath(sys.argv[1])
parent = os.path.dirname(talkdsl)
skip = {".git", "node_modules", "bin", "obj", "Generated", ".build"}

for name in sorted(os.listdir(parent)):
    sibling = os.path.join(parent, name)
    if os.path.abspath(sibling) == talkdsl or not os.path.isdir(sibling):
        continue
    git = os.path.join(sibling, ".git")
    if not (os.path.isdir(git) or os.path.isfile(git)):
        continue
    for dirpath, dirnames, filenames in os.walk(sibling):
        dirnames[:] = [d for d in dirnames if d not in skip]
        if os.path.basename(dirpath) != "Tests":
            continue
        if not os.path.basename(os.path.dirname(dirpath)).endswith("-TalkDSL"):
            continue
        for filename in filenames:
            if filename.endswith(".cs"):
                print(os.path.join(dirpath, filename))
