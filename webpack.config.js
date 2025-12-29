const { withModuleFederation } = require('@nx/angular/module-federation');
const config = require('./module-federation.config');
const TerserPlugin = require('terser-webpack-plugin');

const webpackConfig = withModuleFederation(config, { dts: false });

const isDevelopment = process.env.NODE_ENV === 'development';

webpackConfig.optimization = webpackConfig.optimization || {};

if (isDevelopment) {
  webpackConfig.optimization.minimize = false;
  webpackConfig.devtool = 'eval-source-map';
} else {
  webpackConfig.optimization.minimizer =
    webpackConfig.optimization.minimizer || [];
  webpackConfig.optimization.minimizer.push(
    new TerserPlugin({
      terserOptions: {
        keep_fnames: true,
        keep_classnames: true,
        mangle: {
          reserved: [],
        },
      },
    })
  );
}

module.exports = webpackConfig;
