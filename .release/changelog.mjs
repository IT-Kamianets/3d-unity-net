// Changesets resolves its changelog generator from the folder of .changeset/config.json, where no
// node_modules exists (the toolchain lives in .release). This file is the bridge: the config points here.
export { default } from '@changesets/changelog-github';
