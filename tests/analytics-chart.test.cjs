const { test } = require('node:test');
const assert = require('node:assert/strict');
const { value, correlation, group } = require('../src/CognitiveLoad.AdminWeb/wwwroot/js/experiment-analytics.js');
test('missing observations stay missing, zero is valid and time uses seconds', () =>
{
	assert.equal(value({ t: null }, ['t', 'time', .001]), null);
	assert.equal(value({ t: 0 }, ['t', 'time', .001]), 0);
	assert.equal(value({ t: 1500 }, ['t', 'time', .001]), 1.5);
});
test('constant metrics have no correlation', () =>
{
	assert.equal(correlation([{
		x: 1,
		y: 2
	}, {
		x: 1,
		y: 3
	}, {
		x: 1,
		y: 4
	}]), null);
	assert.equal(correlation([{
		x: 1,
		y: 2
	}, {
		x: 2,
		y: 4
	}, {
		x: 3,
		y: 6
	}]), 1);
});
test('group means retain counts and category identity', () =>
{
	assert.deepEqual(group([{
		x: 'IT',
		y: 2
	}, {
		x: 'IT',
		y: 4
	}, {
		x: 'Study',
		y: 8
	}]), [{
		x: 'IT',
		y: 3,
		n: 2
	}, {
		x: 'Study',
		y: 8,
		n: 1
	}]);
});
