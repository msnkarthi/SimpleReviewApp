const { env } = require('process');

const target = env.ASPNETCORE_HTTPS_PORT
  ? `https://localhost:${env.ASPNETCORE_HTTPS_PORT}`
  : env.ASPNETCORE_URLS
    ? env.ASPNETCORE_URLS.split(';')[0]
    : 'https://localhost:7090';

// Paths the API handles. Everything else belongs to the Angular router.
module.exports = [
  {
    context: ['/api', '/auth', '/health', '/openapi', '/swagger'],
    target,
    secure: false,
  },
];
