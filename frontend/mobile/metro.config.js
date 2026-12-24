const { getDefaultConfig } = require("expo/metro-config");
const { withNativeWind } = require("nativewind/metro");

module.exports = withNativeWind(getDefaultConfig(__dirname), {
  input: "./src/global.css",
  // NativeWind counts sizes from 14 by default, which makes everything smaller than in the design.
  inlineRem: 16,
});
