const isStable = process.env.GITHUB_REF_NAME == 'master';

const changelog = ['@semantic-release/changelog', { changelogFile: 'CHANGELOG.md' }];
const commitChangelog = [
    '@semantic-release/git',
    {
        assets: ['CHANGELOG.md'],
        message: 'chore(release): ${nextRelease.version} [skip ci]\n\n${nextRelease.notes}'
    },
];

module.exports = {
    branches: ['master', {name: 'dev', prerelease: true}],
    plugins: [
        '@semantic-release/commit-analyzer',
        '@semantic-release/release-notes-generator',
        ...(isStable ? [changelog, commitChangelog] : [])
    ]
}