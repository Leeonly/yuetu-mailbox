export default defineAppConfig({
  pages: [
    'pages/index/index',
    'pages/write/index',
    'pages/detail/index',
    'pages/mine/index',
    'pages/agreement/index'
  ],
  window: {
    backgroundTextStyle: 'dark',
    backgroundColor: '#FBF4E6',
    navigationBarBackgroundColor: '#FBF4E6',
    navigationBarTitleText: '悦途信箱',
    navigationBarTextStyle: 'black'
  },
  tabBar: {
    color: '#9C8B7A',
    selectedColor: '#C98A4B',
    backgroundColor: '#FFFDF8',
    borderStyle: 'white',
    list: [
      { pagePath: 'pages/index/index', text: '信箱墙' },
      { pagePath: 'pages/mine/index', text: '我的' }
    ]
  }
})
