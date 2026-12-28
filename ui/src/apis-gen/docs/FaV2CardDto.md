
# FaV2CardDto


## Properties

Name | Type
------------ | -------------
`id` | string
`code` | string
`name` | string
`categoryId` | string
`attr` | number
`dept` | string
`location` | string
`manager` | string
`occupant` | string
`startDate` | Date
`originValue` | number
`accumulatedDepreciation` | number
`impairment` | number
`status` | number
`physicalState` | number
`pendingDisposal` | boolean
`revision` | number
`versionId` | string
`versionSeq` | number
`method` | number
`months` | number
`residualRate` | number
`baseAmount` | number
`paused` | boolean

## Example

```typescript
import type { FaV2CardDto } from ''

// TODO: Update the object below with actual values
const example = {
  "id": null,
  "code": null,
  "name": null,
  "categoryId": null,
  "attr": null,
  "dept": null,
  "location": null,
  "manager": null,
  "occupant": null,
  "startDate": null,
  "originValue": null,
  "accumulatedDepreciation": null,
  "impairment": null,
  "status": null,
  "physicalState": null,
  "pendingDisposal": null,
  "revision": null,
  "versionId": null,
  "versionSeq": null,
  "method": null,
  "months": null,
  "residualRate": null,
  "baseAmount": null,
  "paused": null,
} satisfies FaV2CardDto

console.log(example)

// Convert the instance to a JSON string
const exampleJSON: string = JSON.stringify(example)
console.log(exampleJSON)

// Parse the JSON string back to an object
const exampleParsed = JSON.parse(exampleJSON) as FaV2CardDto
console.log(exampleParsed)
```

[[Back to top]](#) [[Back to API list]](../README.md#api-endpoints) [[Back to Model list]](../README.md#models) [[Back to README]](../README.md)


